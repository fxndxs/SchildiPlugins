using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiStats.Configuration;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Services;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Moq;
using MusicTrack = MediaBrowser.Controller.Entities.Audio.Audio;
using Xunit;

namespace Jellyfin.Plugin.SchildiStats.Tests;

internal sealed class FakeStatsTime(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start.ToUniversalTime();
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan d) => _now = _now.Add(d);
}

internal sealed class StaticStatsConfig(PluginConfiguration cfg) : IStatsConfigurationProvider
{
    public PluginConfiguration Current => cfg;
    public string PluginVersion => "2.0.0";
}

internal sealed class EmptyLiveProvider : ILiveWatchtimeProvider
{
    public IReadOnlyList<DailyWatchtimeDelta> GetUnflushedDeltas(Guid userId) => [];
}

internal sealed class TempStatsPath : IPluginDataPathProvider, IDisposable
{
    public TempStatsPath()
    {
        DataDirectoryPath = Path.Combine(Path.GetTempPath(), $"schildi-stats-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(DataDirectoryPath);
    }

    public string DataDirectoryPath { get; }
    public void Dispose() { try { if (Directory.Exists(DataDirectoryPath)) Directory.Delete(DataDirectoryPath, true); } catch { } }
}

public sealed class StatsWrappedAndQuotaTests
{
    private static User MakeUser(string name, bool admin = false)
    {
        var u = new User(name, "default", "default");
        u.Permissions.Add(new Permission(PermissionKind.IsAdministrator, admin));
        return u;
    }

    [Fact]
    public async Task Export_RestoresIntoAnotherStore_AndForeignJsonIsRejected()
    {
        using var source = new TempStatsPath();
        using var target = new TempStatsPath();
        var from = new JsonStatsStore(source);
        var into = new JsonStatsStore(target);
        var user = Guid.NewGuid();
        var start = new DateTimeOffset(2025, 3, 1, 20, 0, 0, TimeSpan.Zero);
        await from.AddSessionAsync(new StatsSessionRecord
        {
            Id = Guid.NewGuid(), UserId = user, ItemId = Guid.NewGuid(), ItemName = "Dune", ItemType = "Movie",
            ActiveSeconds = 3600, StartedAtUtc = start, EndedAtUtc = start.AddHours(1)
        }, alsoAddDailyDelta: true, CancellationToken.None);
        await into.SavePreferencesAsync(new UserStatsPreferencesRecord { UserId = user, TrackingEnabled = false }, CancellationToken.None);

        // Ein fremdes JSON (z. B. leeres Objekt) darf den Stand nicht als „leer“ überschreiben.
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => into.RestoreAsync("{}"u8.ToArray(), CancellationToken.None));
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => into.RestoreAsync("kein json"u8.ToArray(), CancellationToken.None));
        Assert.Single(await into.GetAllPreferencesAsync(CancellationToken.None));

        await into.RestoreAsync(await from.ExportAsync(CancellationToken.None), CancellationToken.None);
        Assert.Equal("Dune", Assert.Single(await into.GetSessionsAsync(user, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).ItemName);
        Assert.Equal(3600, (await into.GetDailyBucketsAsync(user, DateOnly.MinValue, DateOnly.MaxValue, CancellationToken.None)).Sum(b => b.TotalSeconds));
        Assert.Empty(await into.GetAllPreferencesAsync(CancellationToken.None));
        Assert.True(File.Exists(Path.Combine(target.DataDirectoryPath, "stats.json.before-restore")));
    }

    [Fact]
    public void ZeroRetentionAndRange_MeanNoLimit_WithoutDateOverflow()
    {
        var cfg = new PluginConfiguration { SessionRetentionDays = 0, MaxRangeDays = 0 };
        Assert.True(DateTimeOffset.UtcNow.AddDays(-cfg.GetEffectiveRetentionDays()).Year < 1950);
        Assert.True(cfg.GetEffectiveMaxRangeDays() > 36000);
        Assert.Equal(30, new PluginConfiguration { SessionRetentionDays = 5 }.GetEffectiveRetentionDays());
        Assert.Equal(0, new PluginConfiguration().SessionRetentionDays);

        // Gespeicherte alte Standardwerte werden einmal auf „ohne Grenze“ umgestellt, danach nie wieder.
        var old = new PluginConfiguration { MaxRangeDays = 365, SessionRetentionDays = 730 };
        Assert.True(old.ApplyNoLimitDefaults());
        Assert.Equal((0, 0), (old.MaxRangeDays, old.SessionRetentionDays));
        old.SessionRetentionDays = 730;
        Assert.False(old.ApplyNoLimitDefaults());
        Assert.Equal(730, old.SessionRetentionDays);
    }

    [Fact]
    public void ActivePlaybackSession_SplitsMidnightAndIgnoresPausedTime()
    {
        var start = new DateTimeOffset(2026, 12, 13, 23, 55, 0, TimeSpan.Zero);
        var s = new ActivePlaybackSession(Guid.NewGuid(), Guid.NewGuid(), "Interstellar", "Movie", null, null, ["Sci-Fi"], "Schildi", start, isPaused: false);

        s.Advance(start.AddMinutes(10), isPaused: true, TimeSpan.FromMinutes(15));  // 5 min day 1 + 5 min day 2
        s.Advance(start.AddMinutes(20), isPaused: false, TimeSpan.FromMinutes(15)); // 10 min paused -> ignored

        var deltas = s.TakeFlushDeltas(15);
        Assert.Equal(2, deltas.Count);
        Assert.Equal(300, deltas.First(d => d.UtcDate == new DateOnly(2026, 12, 13)).AddedSeconds);
        Assert.Equal(300, deltas.First(d => d.UtcDate == new DateOnly(2026, 12, 14)).AddedSeconds);
        Assert.Equal(600, s.TotalActiveSeconds);
    }

    [Fact]
    public async Task Trending_RanksTitlesAcrossUsersByPlays()
    {
        using var path = new TempStatsPath();
        using var statsStore = new JsonStatsStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 13, 22, 30, 0, TimeSpan.Zero));
        var cfg = new StaticStatsConfig(new PluginConfiguration());
        var alex = MakeUser("Alex");
        var max = MakeUser("Max");
        var movie = new Movie { Id = Guid.NewGuid(), Name = "Dune" };
        var series = new Series { Id = Guid.NewGuid(), Name = "Severance" };
        var hidden = Guid.NewGuid();
        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById<BaseItem>(movie.Id, It.IsAny<User>())).Returns(movie);
        library.Setup(l => l.GetItemById<BaseItem>(series.Id, It.IsAny<User>())).Returns(series);
        var svc = new StatsReportService(new Mock<IUserManager>().Object, library.Object, statsStore, cfg, new EmptyLiveProvider(), time);

        async Task Add(User user, Guid itemId, string type, long seconds, Guid? seriesId = null, int daysAgo = 1)
        {
            var end = time.GetUtcNow().AddDays(-daysAgo);
            await statsStore.AddSessionAsync(new StatsSessionRecord
            {
                Id = Guid.NewGuid(), UserId = user.Id, ItemId = itemId, ItemName = "x", ItemType = type,
                SeriesId = seriesId, SeriesName = seriesId.HasValue ? "Severance" : null,
                ActiveSeconds = seconds, StartedAtUtc = end.AddSeconds(-seconds), EndedAtUtc = end
            }, alsoAddDailyDelta: false, CancellationToken.None);
        }

        await Add(alex, movie.Id, "Movie", 7200);
        await Add(alex, Guid.NewGuid(), "Episode", 3000, series.Id);
        await Add(max, Guid.NewGuid(), "Episode", 3000, series.Id);       // both users: 100 min on the series
        await Add(max, Guid.NewGuid(), "Audio", 99999);                   // audiobooks are not trending titles
        await Add(max, hidden, "Movie", 99999);                           // caller may not see it
        await Add(max, movie.Id, "Movie", 99999, daysAgo: 40);            // outside the window

        var trending = await svc.GetTrendingAsync(alex, 30, 10, CancellationToken.None);

        Assert.Equal([series.Id, movie.Id], trending.Select(t => t.ItemId));
        Assert.Equal("Series", trending[0].ItemType);
        Assert.Equal(2, trending[0].Plays);       // two episodes, one per user
        Assert.Equal(6000, trending[0].TotalSeconds);
        Assert.Equal(1, trending[1].Plays);       // no runtime known: counts once
        Assert.Equal(7200, trending[1].TotalSeconds);
    }

    [Fact]
    public async Task Wrapped_RanksMoviesByViewingsAndSeriesByTime()
    {
        using var path = new TempStatsPath();
        using var statsStore = new JsonStatsStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 13, 22, 30, 0, TimeSpan.Zero));
        var user = MakeUser("Max");
        var library = new Mock<ILibraryManager>();
        Guid MovieOf(double hours)
        {
            var movie = new Movie { Id = Guid.NewGuid(), RunTimeTicks = TimeSpan.FromHours(hours).Ticks };
            library.Setup(l => l.GetItemById(movie.Id)).Returns(movie);
            return movie.Id;
        }

        var userData = new Mock<IUserDataManager>();
        var svc = new WrappedService(new Mock<IUserManager>().Object, library.Object, statsStore, new StaticStatsConfig(new PluginConfiguration()), time, userData.Object);

        async Task Add(Guid itemId, string type, long seconds, Guid? seriesId = null)
        {
            var end = time.GetUtcNow().AddDays(-1);
            await statsStore.AddSessionAsync(new StatsSessionRecord
            {
                Id = Guid.NewGuid(), UserId = user.Id, ItemId = itemId, ItemName = "x", ItemType = type, SeriesId = seriesId,
                ActiveSeconds = seconds, StartedAtUtc = end.AddSeconds(-seconds), EndedAtUtc = end
            }, alsoAddDailyDelta: true, CancellationToken.None);
        }

        var chunked = MovieOf(2);      // one viewing in four bites (+ a bit of rewinding)
        for (var i = 0; i < 4; i++) await Add(chunked, "Movie", 1850);
        var twice = MovieOf(80 / 60.0); // short, but watched twice, each time stopped at the credits (90 %)
        await Add(twice, "Movie", 4320);
        await Add(twice, "Movie", 4320);
        var long3h = MovieOf(3);       // longest time, seen once in one sitting
        await Add(long3h, "Movie", 10800);
        var dropped = MovieOf(3);      // started, stopped before the middle: no top movie
        await Add(dropped, "Movie", 5000);
        var loved = MovieOf(1.5);      // seen once like long3h, but a favorite
        await Add(loved, "Movie", 5400);
        userData.Setup(u => u.GetUserData(user, It.Is<BaseItem>(i => i.Id == loved))).Returns(new UserItemData { Key = "loved", IsFavorite = true });
        var binged = Guid.NewGuid();   // three short episodes: more episodes, less time
        foreach (var _ in Enumerable.Range(0, 3)) await Add(Guid.NewGuid(), "Episode", 1200, binged);
        var rewatched = Guid.NewGuid(); // one long episode, three times: more time wins
        var episode = Guid.NewGuid();
        foreach (var _ in Enumerable.Range(0, 3)) await Add(episode, "Episode", 3000, rewatched);

        var wrapped = (await svc.GetWrappedAsync(user, null, 2026, null, null, CancellationToken.None)).Value!;

        Assert.Equal([twice, loved, long3h, chunked], wrapped.TopMovies.Select(m => m.ItemId));
        Assert.Equal([2, 1, 1, 1], wrapped.TopMovies.Select(m => m.Plays ?? -1));
        Assert.Equal([rewatched, binged], wrapped.TopSeries.Select(s => s.ItemId));
        Assert.Equal([1, 3], wrapped.TopSeries.Select(s => s.Plays ?? -1));
    }

    [Theory]
    [InlineData(new[] { 0.9, 0.9 }, false, 2)]              // twice, stopped at the credits
    [InlineData(new[] { 0.26, 0.26, 0.26, 0.26 }, false, 1)] // once in four bites
    [InlineData(new[] { 0.6, 0.6 }, true, 2)]               // twice at 1.5×, both to the end
    [InlineData(new[] { 0.6, 0.6 }, false, 1)]              // the same in imported history: no end marker
    [InlineData(new[] { 1.0, 0.3, 0.3, 0.3 }, false, 2)]    // once in one sitting, once in bites
    [InlineData(new[] { 0.13 }, false, 0)]                  // only started
    public void Viewings_CountFullViewingsFromWatchTime(double[] shares, bool reachedEnd, int expected)
    {
        var start = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
        var sessions = shares.Select((share, i) => new StatsSessionRecord
        {
            ActiveSeconds = (long)(share * 6000), StartedAtUtc = start.AddDays(i), ReachedEnd = reachedEnd
        });
        Assert.Equal(expected, StatsCategoryHelper.Viewings(sessions, 6000));
    }

    [Fact]
    public void Viewings_WatchingOnlyTheEndingAgainDoesNotCount()
    {
        var start = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);
        StatsSessionRecord Sitting(double share, int day) =>
            new() { ActiveSeconds = (long)(share * 6000), StartedAtUtc = start.AddDays(day), ReachedEnd = true };
        Assert.Equal(1, StatsCategoryHelper.Viewings([Sitting(1.0, 0), Sitting(0.1, 1)], 6000));
    }

    [Fact]
    public async Task Buddy_IsTheOptedInUserWithTheMostSimilarYear()
    {
        using var path = new TempStatsPath();
        using var statsStore = new JsonStatsStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 13, 22, 30, 0, TimeSpan.Zero));
        var me = MakeUser("Max");
        var ana = MakeUser("Ana");   // opted in, both of her titles are mine
        var ben = MakeUser("Ben");   // opted in, only one shared title
        var cleo = MakeUser("Cleo"); // same titles as me, but not opted in
        var users = new Mock<IUserManager>();
        foreach (var u in new[] { me, ana, ben, cleo }) users.Setup(m => m.GetUserById(u.Id)).Returns(u);
        var svc = new WrappedService(users.Object, new Mock<ILibraryManager>().Object, statsStore,
            new StaticStatsConfig(new PluginConfiguration { EnableLeaderboard = true }), time);
        foreach (var u in new[] { ana, ben })
            await statsStore.SavePreferencesAsync(new UserStatsPreferencesRecord { UserId = u.Id, ShowOnLeaderboard = true }, CancellationToken.None);

        var dune = Guid.NewGuid();
        var dark = Guid.NewGuid();
        var heat = Guid.NewGuid();
        async Task Add(User user, Guid itemId, string name, long seconds, Guid? seriesId = null)
        {
            var end = time.GetUtcNow().AddDays(-3);
            await statsStore.AddSessionAsync(new StatsSessionRecord
            {
                Id = Guid.NewGuid(), UserId = user.Id, ItemId = itemId, ItemName = name, ItemType = seriesId.HasValue ? "Episode" : "Movie",
                SeriesId = seriesId, SeriesName = seriesId.HasValue ? name : null,
                ActiveSeconds = seconds, StartedAtUtc = end.AddSeconds(-seconds), EndedAtUtc = end
            }, alsoAddDailyDelta: false, CancellationToken.None);
        }

        await Add(me, dune, "Dune", 3000);
        await Add(me, Guid.NewGuid(), "Dark", 9000, dark); // an episode: counts toward the series
        await Add(me, heat, "Heat", 1000);
        await Add(ana, dune, "Dune", 100);
        await Add(ana, Guid.NewGuid(), "Dark", 100, dark);
        await Add(ben, dune, "Dune", 100);
        await Add(ben, Guid.NewGuid(), "Other", 100);
        foreach (var id in new[] { dune, heat }) await Add(cleo, id, "x", 100);
        await Add(cleo, Guid.NewGuid(), "Dark", 100, dark);

        var buddy = (await svc.GetBuddyAsync(me, 2026, "video", CancellationToken.None)).Value!;
        Assert.Equal(ana.Id, buddy.UserId);
        Assert.Equal(2, buddy.SharedCount);
        // 2 / sqrt(3 * 2) = 81.65 % -> 82 % (nicht 100 % durch Teilen durch die kleinere Liste)
        Assert.Equal(82, buddy.MatchPercent);
        Assert.Equal(["Dark", "Dune"], buddy.SharedTitles);

        // Nobody shares two titles with Ben's year → no buddy for him.
        Assert.Equal(StatsOperationStatus.NotFound, (await svc.GetBuddyAsync(ben, 2026, null, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task Wrapped_FiltersByMediumAndStillReportsEveryMedium()
    {
        using var path = new TempStatsPath();
        using var statsStore = new JsonStatsStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 13, 22, 30, 0, TimeSpan.Zero));
        var user = MakeUser("Max");
        var song = new MusicTrack { Id = Guid.NewGuid(), Name = "Song", Artists = ["Band"] };
        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById(song.Id)).Returns(song);
        var svc = new WrappedService(new Mock<IUserManager>().Object, library.Object, statsStore, new StaticStatsConfig(new PluginConfiguration()), time);

        async Task Add(Guid itemId, string type, long seconds)
        {
            var end = time.GetUtcNow().AddDays(-1);
            await statsStore.AddSessionAsync(new StatsSessionRecord
            {
                Id = Guid.NewGuid(), UserId = user.Id, ItemId = itemId, ItemName = "x", ItemType = type,
                ActiveSeconds = seconds, StartedAtUtc = end.AddSeconds(-seconds), EndedAtUtc = end
            }, alsoAddDailyDelta: true, CancellationToken.None);
        }

        await Add(Guid.NewGuid(), "Movie", 3600);
        await Add(song.Id, "Audio", 600);
        await Add(Guid.NewGuid(), "Book", 1200);

        var all = (await svc.GetWrappedAsync(user, null, 2026, null, null, CancellationToken.None)).Value!;
        Assert.Equal(5400, all.TotalSeconds);

        var music = (await svc.GetWrappedAsync(user, null, 2026, null, "music", CancellationToken.None)).Value!;
        Assert.Equal(600, music.TotalSeconds);
        Assert.Equal(600, music.MonthlySeconds[11]);
        Assert.Equal(600, music.Breakdown.AudioSeconds);
        Assert.Equal(0, music.Breakdown.MovieSeconds);
        Assert.Equal("Band", Assert.Single(music.TopSongs).Subtitle);
        Assert.Empty(music.TopMovies);
        Assert.Equal(new Dictionary<string, long> { ["Video"] = 3600, ["Music"] = 600, ["Books"] = 1200 }, music.MediaSeconds);
    }

    [Fact]
    public async Task ReadingSessionWrappedLeaderboardAndQuotas_WorkEndToEnd()
    {
        using var path = new TempStatsPath();
        using var statsStore = new JsonStatsStore(path);
        using var quotaStore = new JsonQuotaStore(path);
        var time = new FakeStatsTime(new DateTimeOffset(2026, 12, 13, 22, 30, 0, TimeSpan.Zero));
        var cfg = new StaticStatsConfig(new PluginConfiguration());

        var admin = MakeUser("Alex", admin: true);
        var kid = MakeUser("Max");
        var book = new Book { Id = Guid.NewGuid(), Name = "Dune", Genres = ["Sci-Fi"] };

        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUserById(admin.Id)).Returns(admin);
        users.Setup(u => u.GetUserById(kid.Id)).Returns(kid);

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById<BaseItem>(book.Id, It.IsAny<User>())).Returns(book);

        var sessions = new Mock<ISessionManager>();
        sessions.Setup(s => s.Sessions).Returns([]);

        var reportSvc = new StatsReportService(users.Object, library.Object, statsStore, cfg, new EmptyLiveProvider(), time);
        var wrappedSvc = new WrappedService(users.Object, library.Object, statsStore, cfg, time);
        var quotaSvc = new QuotaService(users.Object, quotaStore, statsStore, new EmptyLiveProvider(), sessions.Object, cfg, time);

        // Opt-in to leaderboard & record reading session
        await reportSvc.UpdatePreferencesAsync(kid, new UpdateStatsPreferencesRequest { TrackingEnabled = true, ShowOnLeaderboard = true }, CancellationToken.None);
        var reading = await reportSvc.RecordReadingSessionAsync(kid, new ReadingSessionRequest
        {
            ItemId = book.Id,
            DurationSeconds = 3600,
            ClientName = "SchildiBooks"
        }, CancellationToken.None);
        Assert.Equal(StatsOperationStatus.Ok, reading.Status);

        var report = await reportSvc.GetReportAsync(kid, null, 7, CancellationToken.None);
        Assert.Equal(3600, report.Value!.Breakdown.BookSeconds);
        Assert.Equal(1, report.Value.CurrentStreakDays);

        // Wrapped detects NightOwl chronotype (21:30–22:30 UTC), Sci-Fi genre, top item
        var wrapped = await wrappedSvc.GetWrappedAsync(kid, null, 2026, null, null, CancellationToken.None);
        Assert.Equal(StatsOperationStatus.Ok, wrapped.Status);
        Assert.Equal(3600, wrapped.Value!.TotalSeconds);
        Assert.Equal("Sci-Fi", wrapped.Value.TopGenres[0].Name);
        Assert.Equal("Dune", Assert.Single(wrapped.Value.TopBooks).Name);
        Assert.Equal(3600, wrapped.Value.MonthlySeconds[11]);
        Assert.Empty(wrapped.Value.TopSongs);

        // Opt-in leaderboard lists Max
        var lb = await wrappedSvc.GetLeaderboardAsync(admin, 30, CancellationToken.None);
        Assert.Single(lb.Value!);
        Assert.Equal("Max", lb.Value![0].UserName);

        // Daily quota 60 min -> already 60 min used -> exceeded; grant +15 min bonus -> no longer exceeded
        var q1 = await quotaSvc.SetQuotaAsync(admin, kid.Id, 60, CancellationToken.None);
        Assert.True(q1.Value!.IsExceeded);
        Assert.Equal(0, q1.Value.RemainingMinutesToday);

        var q2 = await quotaSvc.GrantBonusAsync(admin, kid.Id, 15, CancellationToken.None);
        Assert.False(q2.Value!.IsExceeded);
        Assert.Equal(15, q2.Value.RemainingMinutesToday);
    }
}
