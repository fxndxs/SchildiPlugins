using System.Globalization;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MusicTrack = MediaBrowser.Controller.Entities.Audio.Audio;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Pure calculations for Wrapped reports: genres, highlights, first/last title, wall items, and buddy similarity.</summary>
internal static class WrappedMetrics
{
    private const long MinMomentSeconds = 5 * 60;
    private const long MinMusicMomentSeconds = 30;

    public static string? ParseMedium(string? media) =>
        media?.ToUpperInvariant() switch { "VIDEO" => "Video", "MUSIC" => "Music", "BOOKS" => "Books", _ => null };

    public static bool IsAudiobook(StatsSessionRecord session, Func<Guid, BaseItem?> lookup) =>
        session.ItemType == "AudioBook" || (session.ItemType == "Audio" && lookup(session.ItemId) is AudioBook);

    public static string? MediumOfSession(StatsSessionRecord session, Func<Guid, BaseItem?> lookup) => session.ItemType switch
    {
        "Movie" or "Episode" => "Video",
        "Book" or "AudioBook" => "Books",
        "Audio" => lookup(session.ItemId) switch { AudioBook => "Books", MusicTrack => "Music", _ => null },
        _ => null
    };

    /// <summary>
    /// Top genres with share relative to the total time of the filtered sessions (not the sum of genre times,
    /// so multi-genre titles can contribute their full share to each of their genres).
    /// </summary>
    public static List<WrappedGenreDto> ComputeTopGenres(IReadOnlyList<StatsSessionRecord> sessions)
    {
        var totalSeconds = Math.Max(1L, sessions.Sum(s => s.ActiveSeconds));
        var genreTotals = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in sessions)
        {
            // Ein Titel darf dasselbe Genre pro Sitzung nicht doppelt zählen.
            foreach (var g in s.Genres.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                genreTotals[g] = genreTotals.GetValueOrDefault(g) + s.ActiveSeconds;
            }
        }

        return genreTotals
            .OrderByDescending(k => k.Value)
            .Take(5)
            .Select(k => new WrappedGenreDto
            {
                Name = k.Key,
                TotalSeconds = k.Value,
                Percentage = Math.Round((k.Value * 100.0) / totalSeconds, 1)
            })
            .ToList();
    }

    /// <summary>
    /// Strongest titles for a record day or busiest month: up to the strongest series and strongest movie for video,
    /// otherwise the strongest single title; ordered by total time descending.
    /// </summary>
    public static List<TopItemDto> ComputeHighlights(IEnumerable<StatsSessionRecord> sessions, string? medium, Func<Guid, BaseItem?> lookup)
    {
        var list = sessions.Where(s => s.ActiveSeconds > 0).ToList();
        if (list.Count == 0) return [];

        TopItemDto? bestMovie = list
            .Where(s => s.ItemType == "Movie")
            .GroupBy(s => s.ItemId)
            .Select(g => new TopItemDto
            {
                ItemId = g.Key,
                Name = g.First().ItemName,
                ItemType = "Movie",
                TotalSeconds = g.Sum(x => x.ActiveSeconds),
                SessionCount = g.Count()
            })
            .OrderByDescending(x => x.TotalSeconds)
            .FirstOrDefault();

        TopItemDto? bestSeries = list
            .Where(s => s.SeriesId.HasValue)
            .GroupBy(s => s.SeriesId!.Value)
            .Select(g => new TopItemDto
            {
                ItemId = g.Key,
                Name = g.First().SeriesName ?? g.First().ItemName,
                ItemType = "Series",
                SeriesId = g.Key,
                SeriesName = g.First().SeriesName,
                TotalSeconds = g.Sum(x => x.ActiveSeconds),
                SessionCount = g.Count()
            })
            .OrderByDescending(x => x.TotalSeconds)
            .FirstOrDefault();

        if (medium == "Video")
        {
            return new[] { bestSeries, bestMovie }
                .Where(x => x is not null)
                .Cast<TopItemDto>()
                .OrderByDescending(x => x.TotalSeconds)
                .ToList();
        }

        TopItemDto? bestOther = list
            .Where(s => s.ItemType != "Movie" && !s.SeriesId.HasValue)
            .Select(s => (Session: s, Target: ResolveNonVideoTitle(s, lookup)))
            .Where(x => x.Target.ItemId != Guid.Empty)
            .GroupBy(x => x.Target.ItemId)
            .Select(g =>
            {
                var first = g.First().Target;
                return new TopItemDto
                {
                    ItemId = first.ItemId,
                    Name = first.Name,
                    ItemType = first.ItemType,
                    Subtitle = first.Subtitle,
                    TotalSeconds = g.Sum(x => x.Session.ActiveSeconds),
                    SessionCount = g.Count()
                };
            })
            .OrderByDescending(x => x.TotalSeconds)
            .FirstOrDefault();

        if (medium is "Music" or "Books")
        {
            return bestOther is not null ? [bestOther] : [];
        }

        // Ungefiltert (Mac): führt Video, dann Serie + Film, sonst der stärkste Einzeltitel.
        var bestVideoSeconds = Math.Max(bestSeries?.TotalSeconds ?? 0, bestMovie?.TotalSeconds ?? 0);
        if (bestVideoSeconds > 0 && bestVideoSeconds >= (bestOther?.TotalSeconds ?? 0))
        {
            return new[] { bestSeries, bestMovie }
                .Where(x => x is not null)
                .Cast<TopItemDto>()
                .OrderByDescending(x => x.TotalSeconds)
                .ToList();
        }

        return bestOther is not null ? [bestOther] : [];
    }

    /// <summary>
    /// First and last notable title of the period, skipping brief previews (under 5 min; under 30 s for music).
    /// Episodes resolve to their series for poster artwork and display name.
    /// </summary>
    public static (WrappedMomentDto? First, WrappedMomentDto? Last) ComputeFirstAndLast(
        IEnumerable<StatsSessionRecord> sessions, Func<Guid, BaseItem?> lookup)
    {
        var qualifying = sessions
            .Where(s =>
            {
                var isMusic = s.ItemType == "Audio" && !IsAudiobook(s, lookup);
                return s.ActiveSeconds >= (isMusic ? MinMusicMomentSeconds : MinMomentSeconds);
            })
            .OrderBy(s => s.StartedAtUtc)
            .ThenBy(s => s.EndedAtUtc)
            .ToList();

        if (qualifying.Count == 0) return (null, null);

        WrappedMomentDto ToMoment(StatsSessionRecord s)
        {
            var isSeries = s.SeriesId.HasValue;
            return new WrappedMomentDto
            {
                ItemId = isSeries ? s.SeriesId!.Value : s.ItemId,
                Name = isSeries ? (s.SeriesName ?? s.ItemName) : s.ItemName,
                ItemType = isSeries ? "Series" : IsAudiobook(s, lookup) ? "AudioBook" : s.ItemType,
                Date = DateOnly.FromDateTime(s.StartedAtUtc.UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            };
        }

        return (ToMoment(qualifying[0]), ToMoment(qualifying[^1]));
    }

    /// <summary>Up to <paramref name="limit"/> distinct title IDs ordered by active time (series instead of episode, album instead of song).</summary>
    public static List<Guid> ComputeWallItemIds(IEnumerable<StatsSessionRecord> sessions, Func<Guid, BaseItem?> lookup, int limit = 40) =>
        sessions
            .Select(s => (Id: CanonicalWallItemId(s, lookup), Seconds: s.ActiveSeconds))
            .Where(x => x.Id != Guid.Empty && x.Seconds > 0)
            .GroupBy(x => x.Id)
            .Select(g => (Id: g.Key, Seconds: g.Sum(x => x.Seconds)))
            .OrderByDescending(x => x.Seconds)
            .Take(limit)
            .Select(x => x.Id)
            .ToList();

    /// <summary>Cosine/Ochiai overlap (<c>shared / sqrt(mine * theirs)</c>) used for both buddy selection and percentage.</summary>
    public static double ComputeBuddySimilarity(int sharedCount, int mineCount, int theirsCount) =>
        sharedCount <= 0 || mineCount <= 0 || theirsCount <= 0
            ? 0
            : sharedCount / Math.Sqrt((double)mineCount * theirsCount);

    /// <summary>Rounded buddy match percentage (0–100) matching <see cref="ComputeBuddySimilarity"/>.</summary>
    public static int ComputeBuddyMatchPercent(int sharedCount, int mineCount, int theirsCount) =>
        (int)Math.Clamp(Math.Round(100.0 * ComputeBuddySimilarity(sharedCount, mineCount, theirsCount)), 0, 100);

    public static Guid AlbumIdOf(MusicTrack track, Func<Guid, BaseItem?> lookup)
    {
        if (BaseItem.LibraryManager is not null && track.AlbumEntity?.Id is { } entityId && entityId != Guid.Empty)
            return entityId;
        if (track.ParentId != Guid.Empty && lookup(track.ParentId) is MusicAlbum)
            return track.ParentId;
        return Guid.Empty;
    }

    private static Guid CanonicalWallItemId(StatsSessionRecord session, Func<Guid, BaseItem?> lookup)
    {
        if (session.SeriesId.HasValue) return session.SeriesId.Value;
        if (session.ItemType == "Audio" && lookup(session.ItemId) is MusicTrack track)
        {
            var albumId = AlbumIdOf(track, lookup);
            if (albumId != Guid.Empty) return albumId;
        }
        return session.ItemId;
    }

    private static (Guid ItemId, string Name, string ItemType, string? Subtitle) ResolveNonVideoTitle(StatsSessionRecord session, Func<Guid, BaseItem?> lookup)
    {
        if (session.ItemType == "Audio")
        {
            var item = lookup(session.ItemId);
            if (item is AudioBook)
                return (session.ItemId, session.ItemName, "AudioBook", null);
            if (item is MusicTrack track)
            {
                var artist = track.AlbumArtists.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a))
                    ?? track.Artists.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));
                var albumId = AlbumIdOf(track, lookup);
                if (albumId != Guid.Empty && !string.IsNullOrWhiteSpace(track.Album))
                    return (albumId, track.Album, "MusicAlbum", artist);
                return (session.ItemId, session.ItemName, "Audio", artist);
            }
        }

        return (session.ItemId, session.ItemName, session.ItemType, null);
    }
}
