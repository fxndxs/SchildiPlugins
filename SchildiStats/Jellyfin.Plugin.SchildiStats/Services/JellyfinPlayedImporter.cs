using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>
/// Estimates history from Jellyfin's own watched status for the time before SchildiStats' first entry per user,
/// e.g. after Playback Reporting already deleted it. Each title becomes one session ending on its last-played date:
/// runtime × play count, plus the resume position of an unfinished title.
/// </summary>
public sealed class JellyfinPlayedImporter
{
    // Bücher nicht: ihre Position ist der Lesefortschritt, keine Zeit.
    private static readonly BaseItemKind[] Kinds =
        [BaseItemKind.Movie, BaseItemKind.Episode, BaseItemKind.Audio, BaseItemKind.AudioBook, BaseItemKind.MusicVideo];

    private readonly IUserManager _users;
    private readonly ILibraryManager _library;
    private readonly IUserDataManager _userData;
    private readonly IStatsStore _store;
    private readonly IStatsConfigurationProvider _config;

    /// <summary>Initializes a new instance of <see cref="JellyfinPlayedImporter"/>.</summary>
    public JellyfinPlayedImporter(IUserManager users, ILibraryManager library, IUserDataManager userData, IStatsStore store, IStatsConfigurationProvider config)
    {
        _users = users;
        _library = library;
        _userData = userData;
        _store = store;
        _config = config;
    }

    /// <summary>Reads every user's watched titles and stores them as estimated, backfilled sessions.</summary>
    public async Task<PlaybackReportingImportResultDto> ImportAsync(CancellationToken ct)
    {
        var cfg = _config.Current;
        var prefs = await _store.GetAllPreferencesAsync(ct).ConfigureAwait(false);
        var minSeconds = cfg.GetEffectiveMinPlaybackSeconds();
        var sessions = new List<StatsSessionRecord>();
        foreach (var user in _users.GetUsers())
        {
            if (cfg.AllowUserPrivacyOverrides && prefs.TryGetValue(user.Id, out var p) && p.TrackingEnabled == false) continue;
            var items = _library.GetItemList(new InternalItemsQuery(user) { IncludeItemTypes = Kinds, Recursive = true, IsPlayed = true })
                .Concat(_library.GetItemList(new InternalItemsQuery(user) { IncludeItemTypes = Kinds, Recursive = true, IsResumable = true }))
                .DistinctBy(i => i.Id)
                .ToList();
            var data = _userData.GetUserDataBatch(items, user);
            foreach (var item in items)
            {
                if (!data.TryGetValue(item.Id, out var d) || d.LastPlayedDate is not { } last) continue;
                var seconds = EstimateSeconds(item.RunTimeTicks, d.Played, d.PlayCount, d.PlaybackPositionTicks);
                if (seconds < minSeconds) continue;
                var end = new DateTimeOffset(last.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(last, DateTimeKind.Utc) : last.ToUniversalTime());
                var episode = item as Episode;
                sessions.Add(new StatsSessionRecord
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    ItemId = item.Id,
                    ItemName = item.Name ?? string.Empty,
                    ItemType = StatsCategoryHelper.ClassifyKind(item),
                    SeriesId = episode is not null && episode.SeriesId != Guid.Empty ? episode.SeriesId : null,
                    SeriesName = episode?.SeriesName,
                    Genres = item.Genres?.ToList() ?? [],
                    ActiveSeconds = seconds,
                    StartedAtUtc = end.AddSeconds(-seconds),
                    EndedAtUtc = end,
                    ClientName = "Estimated from Jellyfin",
                    IsBackfilled = true
                });
            }
        }

        var imported = await _store.ImportEstimatedSessionsAsync(sessions, ct).ConfigureAwait(false);
        return new PlaybackReportingImportResultDto { Rows = sessions.Count, Imported = imported };
    }

    /// <summary>
    /// Runtime × play count (a title marked played counts at least once), plus the resume position when unfinished.
    /// ponytail: a title marked watched by hand looks like one real viewing; Jellyfin keeps no difference.
    /// </summary>
    internal static long EstimateSeconds(long? runTimeTicks, bool played, int playCount, long positionTicks)
    {
        var runtime = Math.Max(0, runTimeTicks ?? 0) / TimeSpan.TicksPerSecond;
        var plays = played ? Math.Max(playCount, 1) : Math.Max(playCount, 0);
        return (runtime * plays) + (played ? 0 : Math.Max(0, positionTicks) / TimeSpan.TicksPerSecond);
    }
}
