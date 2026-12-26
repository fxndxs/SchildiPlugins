using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MusicTrack = MediaBrowser.Controller.Entities.Audio.Audio;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Generates the anonymous server-wide yearly recap (<c>GET /SchildiStats/ServerYear</c>).</summary>
public interface IServerYearService
{
    /// <summary>Builds the anonymous server-wide yearly summary across opted-in users (NotFound with fewer than two participants).</summary>
    Task<StatsOperationResult<ServerYearDto>> GetServerYearAsync(User caller, int? year, string? media, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IServerYearService"/>.</summary>
public sealed class ServerYearService : IServerYearService
{
    private readonly ILibraryManager _library;
    private readonly IStatsStore _store;
    private readonly IStatsConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="ServerYearService"/>.</summary>
    public ServerYearService(ILibraryManager library, IStatsStore store, IStatsConfigurationProvider config)
        : this(library, store, config, TimeProvider.System)
    {
    }

    internal ServerYearService(ILibraryManager library, IStatsStore store, IStatsConfigurationProvider config, TimeProvider time)
    {
        _library = library;
        _store = store;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<ServerYearDto>> GetServerYearAsync(User caller, int? year, string? media, CancellationToken ct)
    {
        if (!_config.Current.EnableWrapped || !_config.Current.EnableLeaderboard)
            return StatsOperationResult<ServerYearDto>.Forbidden("Server year recaps need Wrapped and the leaderboard.");

        // Nur wer der Bestenliste zugestimmt hat, zählt mit – unter zwei Beteiligten gibt es keinen Gemeinschaftsrückblick.
        var prefs = await _store.GetAllPreferencesAsync(ct).ConfigureAwait(false);
        var optedIn = prefs.Where(p => p.Value.ShowOnLeaderboard == true).Select(p => p.Key).ToHashSet();
        if (optedIn.Count < 2) return StatsOperationResult<ServerYearDto>.NotFound("Not enough opted-in participants.");

        var now = _time.GetUtcNow();
        var resolvedYear = Math.Clamp(year ?? now.Year, 2000, now.Year + 1);
        var from = new DateTimeOffset(resolvedYear, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var sessions = await _store.GetSessionsAsync(null, from, from.AddYears(1).AddTicks(-1), ct).ConfigureAwait(false);
        var medium = WrappedMetrics.ParseMedium(media);

        var lookedUp = new Dictionary<Guid, BaseItem?>();
        BaseItem? Lookup(Guid id)
        {
            if (!lookedUp.TryGetValue(id, out var item)) lookedUp[id] = item = _library.GetItemById(id);
            return item;
        }

        var filtered = sessions
            .Where(s => s.ActiveSeconds > 0 && optedIn.Contains(s.UserId) && (medium is null || WrappedMetrics.MediumOfSession(s, Lookup) == medium))
            .ToList();

        var participants = filtered.Select(s => s.UserId).Distinct().Count();
        if (participants < 2) return StatsOperationResult<ServerYearDto>.NotFound("Not enough active participants.");

        var topMovies = new List<ServerYearItemDto>();
        var topSeries = new List<ServerYearItemDto>();
        var topTitles = new List<ServerYearItemDto>();

        if (medium is null or "Video")
        {
            topMovies = Rank(
                caller,
                filtered.Where(s => s.ItemType == "Movie"),
                s => s.ItemId,
                g => new ServerYearItemDto { ItemId = g.Key, Name = g.First().ItemName, ItemType = "Movie" });
            topSeries = Rank(
                caller,
                filtered.Where(s => s.SeriesId.HasValue),
                s => s.SeriesId!.Value,
                g => new ServerYearItemDto { ItemId = g.Key, Name = g.First().SeriesName ?? g.First().ItemName, ItemType = "Series" });
        }

        if (medium == "Music")
        {
            Guid AlbumId(StatsSessionRecord s) =>
                Lookup(s.ItemId) is MusicTrack track ? WrappedMetrics.AlbumIdOf(track, Lookup) : Guid.Empty;
            topTitles = Rank(
                caller,
                filtered.Where(s => AlbumId(s) != Guid.Empty),
                AlbumId,
                g => new ServerYearItemDto
                {
                    ItemId = g.Key,
                    Name = (Lookup(g.First().ItemId) as MusicTrack)?.Album ?? g.First().ItemName,
                    ItemType = "MusicAlbum"
                });
        }
        else if (medium == "Books")
        {
            topTitles = Rank(
                caller,
                filtered,
                s => s.ItemId,
                g => new ServerYearItemDto
                {
                    ItemId = g.Key,
                    Name = g.First().ItemName,
                    ItemType = WrappedMetrics.IsAudiobook(g.First(), Lookup) ? "AudioBook" : "Book"
                });
        }

        return StatsOperationResult<ServerYearDto>.Ok(new ServerYearDto
        {
            Participants = participants,
            TotalSeconds = filtered.Sum(s => s.ActiveSeconds),
            TopMovies = topMovies,
            TopSeries = topSeries,
            TopTitles = topTitles
        });
    }

    private List<ServerYearItemDto> Rank(
        User caller,
        IEnumerable<StatsSessionRecord> source,
        Func<StatsSessionRecord, Guid> key,
        Func<IGrouping<Guid, StatsSessionRecord>, ServerYearItemDto> make) =>
        source.GroupBy(key)
            .Select(g => (
                Item: make(g),
                Viewers: g.Select(x => x.UserId).Distinct().Count(),
                Seconds: g.Sum(x => x.ActiveSeconds)))
            .Where(x => x.Item.ItemId != Guid.Empty)
            .OrderByDescending(x => x.Viewers)
            .ThenByDescending(x => x.Seconds)
            // Only titles the caller may see (library access, parental rating), as in trending.
            .Where(x => _library.GetItemById<BaseItem>(x.Item.ItemId, caller) is not null)
            .Take(3)
            .Select(x =>
            {
                x.Item.Viewers = x.Viewers;
                return x.Item;
            })
            .ToList();
}
