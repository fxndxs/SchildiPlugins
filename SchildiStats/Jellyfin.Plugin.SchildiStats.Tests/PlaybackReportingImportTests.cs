using Jellyfin.Plugin.SchildiStats.Configuration;
using Jellyfin.Plugin.SchildiStats.Services;
using Jellyfin.Plugin.SchildiStats.Storage;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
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
    public async Task JellyfinWatchedStatus_CountsOneViewingBeforeKnownHistory_AndRerunReplaces()
    {
        using var data = new TempStatsPath();
        var store = new JsonStatsStore(data);
        var user = new User("Finn", "default", "default");
        var liveStart = new DateTimeOffset(2026, 9, 15, 20, 0, 0, TimeSpan.Zero);
        await store.AddSessionAsync(new StatsSessionRecord
        {
            Id = Guid.NewGuid(), UserId = user.Id, ItemId = Guid.NewGuid(), ItemName = "Recent", ItemType = "Movie",
            ActiveSeconds = 600, StartedAtUtc = liveStart, EndedAtUtc = liveStart.AddMinutes(10)
        }, alsoAddDailyDelta: true, CancellationToken.None);

        var twoHours = TimeSpan.FromHours(2).Ticks;
        var oldMovie = new Movie { Id = Guid.NewGuid(), Name = "Dune", RunTimeTicks = twoHours };
        var newMovie = new Movie { Id = Guid.NewGuid(), Name = "Covered", RunTimeTicks = twoHours };
        var episode = new Episode { Id = Guid.NewGuid(), Name = "Pilot", RunTimeTicks = twoHours };
        var library = new Mock<ILibraryManager>();
        // Eine abgehakte Staffel: drei Folgen in derselben Minute.
        var ticked = Enumerable.Range(1, 3).Select(n => new Episode { Id = Guid.NewGuid(), Name = $"Ticked {n}", RunTimeTicks = twoHours }).ToList();
        library.Setup(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.IsPlayed == true))).Returns([oldMovie, newMovie, .. ticked]);
        library.Setup(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.IsResumable == true))).Returns([episode]);
        var userData = new Mock<IUserDataManager>();
        var tickedData = ticked.Select((e, n) => (e.Id, Data: new UserItemData
        {
            Key = e.Name, Played = true, PlayCount = 1, LastPlayedDate = new DateTime(2026, 4, 4, 12, 0, n * 10, DateTimeKind.Utc)
        }));
        userData.Setup(u => u.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), user)).Returns(tickedData.ToDictionary(x => x.Id, x => x.Data).Concat(new Dictionary<Guid, UserItemData>
        {
            [oldMovie.Id] = new() { Key = "a", Played = true, PlayCount = 2, LastPlayedDate = new DateTime(2026, 3, 1, 21, 0, 0, DateTimeKind.Utc) },
            [newMovie.Id] = new() { Key = "b", Played = true, PlayCount = 1, LastPlayedDate = new DateTime(2026, 10, 1, 21, 0, 0, DateTimeKind.Utc) },
            [episode.Id] = new() { Key = "c", PlaybackPositionTicks = TimeSpan.FromMinutes(20).Ticks, LastPlayedDate = new DateTime(2026, 5, 2, 20, 0, 0) }
        }).ToDictionary());
        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUsers()).Returns([user]);
        var importer = new JellyfinPlayedImporter(users.Object, library.Object, userData.Object, store, new StaticStatsConfig(new PluginConfiguration()));

        var first = await importer.ImportAsync(CancellationToken.None);
        Assert.Equal(3, first.Rows);
        Assert.Equal(3, first.MarkedByHand);
        Assert.Equal(2, first.Imported); // October is already SchildiStats' own time
        var sessions = await store.GetSessionsAsync(user.Id, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None);
        // Jellyfins Zähler (2) läuft seit Einrichtung des Servers mit und darf nicht alles auf ein Datum legen.
        Assert.Contains(sessions, s => s.ItemId == oldMovie.Id && s.ActiveSeconds == 2 * 3600 && s.IsBackfilled);
        Assert.Contains(sessions, s => s.ItemId == episode.Id && s.ActiveSeconds == 20 * 60 && s.ItemType == "Episode");

        // A second run replaces the first estimate instead of adding to it.
        Assert.Equal(2, (await importer.ImportAsync(CancellationToken.None)).Imported);
        Assert.Equal(3, (await store.GetSessionsAsync(user.Id, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Count);
        var buckets = await store.GetDailyBucketsAsync(null, DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None);
        Assert.Equal(600 + (2 * 3600) + (20 * 60), buckets.Sum(b => b.TotalSeconds));
        Assert.Equal(3, buckets.Sum(b => b.SessionCount));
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
