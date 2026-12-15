using System.Globalization;
using System.Runtime.CompilerServices;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>
/// Imports watch history from the official Playback Reporting plugin (<c>playback_reporting.db</c> in
/// Jellyfin's data folder) as backfilled sessions. Safe to run again, see <see cref="IStatsStore.ImportSessionsAsync"/>.
/// </summary>
public sealed class PlaybackReportingImporter
{
    private readonly IApplicationPaths _paths;
    private readonly ILibraryManager _library;
    private readonly IStatsStore _store;
    private readonly IStatsConfigurationProvider _config;

    /// <summary>Initializes a new instance of <see cref="PlaybackReportingImporter"/>.</summary>
    public PlaybackReportingImporter(IApplicationPaths paths, ILibraryManager library, IStatsStore store, IStatsConfigurationProvider config)
    {
        _paths = paths;
        _library = library;
        _store = store;
        _config = config;
    }

    /// <summary>Reads the Playback Reporting database and stores its rows as backfilled sessions.</summary>
    public async Task<PlaybackReportingImportResultDto> ImportAsync(CancellationToken ct)
    {
        var dbPath = Path.Combine(_paths.DataPath, "playback_reporting.db");
        if (!File.Exists(dbPath))
        {
            return new PlaybackReportingImportResultDto { Error = $"No Playback Reporting database found at {dbPath}." };
        }

        List<PlaybackRow> rows;
        try
        {
            rows = ReadRows(dbPath);
        }
        catch (Exception ex)
        {
            // Also catches a missing SQLite assembly, which surfaces when ReadRows is compiled.
            return new PlaybackReportingImportResultDto { Error = $"Could not read {dbPath}: {ex.Message}" };
        }

        var cfg = _config.Current;
        var prefs = await _store.GetAllPreferencesAsync(ct).ConfigureAwait(false);
        var minSeconds = cfg.GetEffectiveMinPlaybackSeconds();
        var items = new Dictionary<Guid, BaseItem?>();
        var sessions = new List<StatsSessionRecord>();
        foreach (var row in rows)
        {
            if (row.Seconds < minSeconds) continue;
            if (cfg.AllowUserPrivacyOverrides && prefs.TryGetValue(row.UserId, out var p) && p.TrackingEnabled == false) continue;
            if (!items.TryGetValue(row.ItemId, out var item))
            {
                items[row.ItemId] = item = _library.GetItemById(row.ItemId);
            }

            var episode = item as Episode;
            sessions.Add(new StatsSessionRecord
            {
                Id = Guid.NewGuid(),
                UserId = row.UserId,
                ItemId = row.ItemId,
                ItemName = item?.Name ?? row.ItemName,
                ItemType = item is not null ? StatsCategoryHelper.ClassifyKind(item) : StatsCategoryHelper.ClassifyKind(row.ItemType),
                SeriesId = episode is not null && episode.SeriesId != Guid.Empty ? episode.SeriesId : null,
                SeriesName = episode?.SeriesName,
                Genres = item?.Genres?.ToList() ?? [],
                ActiveSeconds = row.Seconds,
                StartedAtUtc = row.StartedUtc,
                EndedAtUtc = row.StartedUtc.AddSeconds(row.Seconds),
                ClientName = row.ClientName,
                IsBackfilled = true
            });
        }

        var imported = await _store.ImportSessionsAsync(sessions, ct).ConfigureAwait(false);
        return new PlaybackReportingImportResultDto { Rows = rows.Count, Imported = imported };
    }

    /// <summary>
    /// Reads <c>PlaybackActivity</c>. Playback Reporting writes <c>DateCreated</c> in server local time
    /// (<c>DateTime.Now</c>) and IDs without dashes; <c>PlayDuration</c> is in seconds.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static List<PlaybackRow> ReadRows(string dbPath)
    {
        var connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DateCreated, UserId, ItemId, ItemType, ItemName, ClientName, PlayDuration FROM PlaybackActivity";
        using var reader = command.ExecuteReader();
        var rows = new List<PlaybackRow>();
        while (reader.Read())
        {
            string? Text(int i) => reader.IsDBNull(i) ? null : reader.GetString(i);
            var date = Text(0);
            if (date is null || reader.IsDBNull(6)
                || !Guid.TryParse(Text(1), out var userId)
                || !Guid.TryParse(Text(2), out var itemId)
                || !DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal | DateTimeStyles.AdjustToUniversal, out var started))
            {
                continue;
            }

            rows.Add(new PlaybackRow(userId, itemId, Text(3) ?? string.Empty, Text(4) ?? string.Empty, Text(5),
                reader.GetInt64(6), new DateTimeOffset(started, TimeSpan.Zero)));
        }

        return rows;
    }

    internal readonly record struct PlaybackRow(
        Guid UserId, Guid ItemId, string ItemType, string ItemName, string? ClientName, long Seconds, DateTimeOffset StartedUtc);
}
