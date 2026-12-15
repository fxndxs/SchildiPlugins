using Jellyfin.Plugin.SchildiStats.Configuration;
using Jellyfin.Plugin.SchildiStats.Services;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Library;
using Microsoft.Data.Sqlite;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiStats.Tests;

public sealed class PlaybackReportingImportTests
{
    [Fact]
    public async Task PlaybackReportingHistory_IsImportedOnceAndStopsAtLiveTracking()
    {
        using var data = new TempStatsPath();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var movie = Guid.NewGuid();
        var episode = Guid.NewGuid();

        // Exactly the table the official plugin creates; dates in server local time, IDs without dashes.
        var dbPath = Path.Combine(data.DataDirectoryPath, "playback_reporting.db");
        using (var db = new SqliteConnection($"Data Source={dbPath}"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = $"""
                create table PlaybackActivity (DateCreated DATETIME NOT NULL, UserId TEXT, ItemId TEXT, ItemType TEXT, ItemName TEXT, PlaybackMethod TEXT, ClientName TEXT, DeviceName TEXT, PlayDuration INT);
                insert into PlaybackActivity values ('2026-11-01 20:00:00.1234567', '{alice:N}', '{movie:N}', 'Movie', 'Interstellar', 'DirectPlay', 'Schildi', 'iPhone', 5400);
                insert into PlaybackActivity values ('2026-11-02 21:00:00', '{alice:N}', '{episode:N}', 'Episode', 'Pilot', 'Transcode', 'Jellyfin Web', 'Mac', 3);
                insert into PlaybackActivity values ('2026-12-20 20:00:00', '{alice:N}', '{movie:N}', 'Movie', 'Interstellar', 'DirectPlay', 'Schildi', 'iPhone', 5400);
                insert into PlaybackActivity values ('2026-10-05 18:30:00', '{bob:N}', '{episode:N}', 'Episode', 'Pilot', 'DirectPlay', 'Schildi', 'TV', 2400);
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();
        var store = new JsonStatsStore(data);
        // Alice is live-tracked since mid-December: her later row is SchildiStats' own time already.
        var liveStart = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        await store.AddSessionAsync(new StatsSessionRecord
        {
            Id = Guid.NewGuid(), UserId = alice, ItemId = movie, ItemName = "Interstellar", ItemType = "Movie",
            ActiveSeconds = 600, StartedAtUtc = liveStart, EndedAtUtc = liveStart.AddMinutes(10)
        }, alsoAddDailyDelta: true, CancellationToken.None);

        var paths = new Mock<IApplicationPaths>();
        paths.Setup(p => p.DataPath).Returns(data.DataDirectoryPath);
        var importer = new PlaybackReportingImporter(paths.Object, Mock.Of<ILibraryManager>(), store, new StaticStatsConfig(new PluginConfiguration()));

        var first = await importer.ImportAsync(CancellationToken.None);
        Assert.Null(first.Error);
        Assert.Equal(4, first.Rows);
        Assert.Equal(2, first.Imported); // Alice's movie + Bob's episode; 3-second row and post-live row skipped

        var sessions = await store.GetSessionsAsync(null, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None);
        var imported = sessions.Where(x => x.IsBackfilled).ToList();
        Assert.Contains(imported, x => x.UserId == alice && x.ActiveSeconds == 5400 && x.ItemType == "Movie" && x.ClientName == "Schildi");
        Assert.Contains(imported, x => x.UserId == bob && x.ItemType == "Episode" && x.ItemName == "Pilot");

        var second = await importer.ImportAsync(CancellationToken.None);
        Assert.Equal(0, second.Imported);
        var buckets = await store.GetDailyBucketsAsync(null, DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None);
        Assert.Equal(600 + 5400 + 2400, buckets.Sum(b => b.TotalSeconds));
    }

    [Fact]
    public async Task MissingPlaybackReportingDatabase_ReportsAnError()
    {
        using var data = new TempStatsPath();
        var paths = new Mock<IApplicationPaths>();
        paths.Setup(p => p.DataPath).Returns(data.DataDirectoryPath);
        var importer = new PlaybackReportingImporter(paths.Object, Mock.Of<ILibraryManager>(), new JsonStatsStore(data), new StaticStatsConfig(new PluginConfiguration()));

        var result = await importer.ImportAsync(CancellationToken.None);
        Assert.Equal(0, result.Imported);
        Assert.NotNull(result.Error);
    }
}
