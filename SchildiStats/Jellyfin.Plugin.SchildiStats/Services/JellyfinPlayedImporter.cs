using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>
/// Estimates history from Jellyfin's own watched status for the time before SchildiStats' first entry per user,
/// e.g. after Playback Reporting already deleted it. Each title becomes one viewing ending on its last-played date:
/// its runtime, or the resume position of an unfinished title. Titles ticked off by hand in bulk are left out.
/// Running it again replaces the earlier estimate.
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
        var skipped = 0;
        foreach (var user in _users.GetUsers())
        {
            if (cfg.AllowUserPrivacyOverrides && prefs.TryGetValue(user.Id, out var p) && p.TrackingEnabled == false) continue;
            var items = _library.GetItemList(new InternalItemsQuery(user) { IncludeItemTypes = Kinds, Recursive = true, IsPlayed = true })
                .Concat(_library.GetItemList(new InternalItemsQuery(user) { IncludeItemTypes = Kinds, Recursive = true, IsResumable = true }))
                .DistinctBy(i => i.Id)
                .ToList();
            var data = _userData.GetUserDataBatch(items, user);
            // Abhaken ohne Datum setzt „zuletzt gesehen“ auf jetzt: ganze abgehakte Staffeln landen in derselben
            // Minute. Angesehen enden nie drei Titel in einer Minute, also zählen solche Häufungen nicht.
            var markedByHand = items
                .Where(i => data.TryGetValue(i.Id, out var d) && d.LastPlayedDate is not null)
                .GroupBy(i => data[i.Id].LastPlayedDate!.Value.Ticks / TimeSpan.TicksPerMinute)
                .Where(g => g.Count() >= 3)
                .SelectMany(g => g.Select(i => i.Id))
                .ToHashSet();
            skipped += markedByHand.Count;
            foreach (var item in items)
            {
                if (markedByHand.Contains(item.Id) || !data.TryGetValue(item.Id, out var d) || d.LastPlayedDate is not { } last) continue;
                var seconds = EstimateSeconds(item.RunTimeTicks, d.Played, d.PlaybackPositionTicks);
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
                    ClientName = StatsSessionRecord.EstimatedClientName,
                    IsBackfilled = true
                });
            }
        }

        var imported = await _store.ReplaceEstimatedSessionsAsync(sessions, ct).ConfigureAwait(false);
        return new PlaybackReportingImportResultDto { Rows = sessions.Count, Imported = imported, MarkedByHand = skipped };
    }

    /// <summary>
    /// One viewing: the runtime of a played title, the resume position of an unfinished one. Jellyfin's play count
    /// is ignored: it adds up since the server was set up and would land entirely on the last-played date.
    /// ponytail: a title marked watched by hand looks like one real viewing; Jellyfin keeps no difference.
    /// </summary>
    internal static long EstimateSeconds(long? runTimeTicks, bool played, long positionTicks) =>
        Math.Max(0, played ? runTimeTicks ?? 0 : positionTicks) / TimeSpan.TicksPerSecond;
}
