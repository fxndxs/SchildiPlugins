using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SchildiWatchtime.Configuration;
using Jellyfin.Plugin.SchildiWatchtime.Models;
using Jellyfin.Plugin.SchildiWatchtime.Services;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiWatchtime.Tests;

public sealed class WatchtimeServiceTests : IDisposable
{
    private readonly TempDataPathProvider _tempPath = new();
    private readonly JsonWatchtimeStore _store;
    private readonly JsonWatchtimePreferencesStore _prefsStore;
    private readonly Mock<IUserManager> _userManager = new();
    private readonly Mock<ILibraryManager> _libraryManager = new();
    private readonly StubLiveWatchtimeProvider _liveProvider = new();

    public WatchtimeServiceTests()
    {
        _store = new JsonWatchtimeStore(_tempPath, NullLogger<JsonWatchtimeStore>.Instance);
        _prefsStore = new JsonWatchtimePreferencesStore(_tempPath, NullLogger<JsonWatchtimePreferencesStore>.Instance);
    }

    public void Dispose()
    {
        _store.Dispose();
        _prefsStore.Dispose();
        _tempPath.Dispose();
    }

    [Fact]
    public async Task GetReport_ReturnsGaplessDays_CategoryBreakdown_AndIncludesUnflushedLiveDeltas()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration());
        var service = new WatchtimeService(_userManager.Object, _libraryManager.Object, _store, _prefsStore, config, _liveProvider, clock);

        var alice = UserFactory.CreateUser("Alice");
        await _store.AddDailyDeltasAsync(
        [
            new DailyWatchtimeDelta(alice.Id, new DateOnly(2026, 12, 4), "Movie", 3600, 1),
            new DailyWatchtimeDelta(alice.Id, new DateOnly(2026, 12, 6), "Episode", 1800, 2),
            new DailyWatchtimeDelta(alice.Id, new DateOnly(2026, 12, 6), "Audio", 600, 3),
            new DailyWatchtimeDelta(alice.Id, new DateOnly(2026, 12, 6), "TvChannel", 300, 1)
        ], CancellationToken.None);

        _liveProvider.Deltas.Add(new DailyWatchtimeDelta(alice.Id, new DateOnly(2026, 12, 6), "Movie", 120, 1));

        var result = await service.GetReportAsync(alice, null, days: 7, null, null, null, null, null, CancellationToken.None);

        Assert.Equal(WatchtimeOperationStatus.Ok, result.Status);
        var report = result.Value!;
        Assert.Equal(7, report.Days);
        Assert.Equal(7, report.Daily.Count);
        Assert.Equal("2026-11-30", report.FromDate);
        Assert.Equal("2026-12-06", report.ToDate);
        Assert.Equal(6420, report.TotalSeconds);
        Assert.Equal(2, report.ActiveDays);
        Assert.Equal(8, report.SessionCount);
        Assert.Equal(3720, report.Breakdown.MovieSeconds);
        Assert.Equal(1800, report.Breakdown.SeriesSeconds);
        Assert.Equal(600, report.Breakdown.AudioSeconds);
        Assert.Equal(300, report.Breakdown.OtherSeconds);
        Assert.Equal(["Audio", "Episode", "Movie", "TvChannel"], report.AvailableItemTypes);
    }

    [Fact]
    public async Task GetReport_ForbidsNonAdminViewingOtherUser_AllowsAdmin()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration());
        var service = new WatchtimeService(_userManager.Object, _libraryManager.Object, _store, _prefsStore, config, _liveProvider, clock);

        var regular = UserFactory.CreateUser("Alice", isAdmin: false);
        var admin = UserFactory.CreateUser("Admin", isAdmin: true);
        var target = UserFactory.CreateUser("Bob", isAdmin: false);
        _userManager.Setup(m => m.GetUserById(target.Id)).Returns(target);

        await _store.AddDailyDeltasAsync([new DailyWatchtimeDelta(target.Id, new DateOnly(2026, 12, 6), "Movie", 900, 1)], CancellationToken.None);

        var forbidden = await service.GetReportAsync(regular, target.Id, 7, null, null, null, null, null, CancellationToken.None);
        Assert.Equal(WatchtimeOperationStatus.Forbidden, forbidden.Status);

        var allowed = await service.GetReportAsync(admin, target.Id, 7, null, null, null, null, null, CancellationToken.None);
        Assert.Equal(WatchtimeOperationStatus.Ok, allowed.Status);
        Assert.Equal(target.Id, allowed.Value!.UserId);
        Assert.Equal(900, allowed.Value.TotalSeconds);
    }

    [Fact]
    public async Task GetReport_WithUtcOffsetMinutes_GroupsLateNightSessionIntoLocalDay()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 23, 45, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration());
        var service = new WatchtimeService(_userManager.Object, _libraryManager.Object, _store, _prefsStore, config, _liveProvider, clock);

        var user = UserFactory.CreateUser("BerlinUser");
        // 23:15 UTC on Dec 6 = 00:15 UTC+01:00 on Dec 7
        await _store.UpsertSessionAsync(new WatchtimeSessionRecord
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            ItemId = Guid.NewGuid(),
            ItemName = "Late Movie",
            ItemType = "Movie",
            StartedAtUtc = new DateTimeOffset(2026, 12, 6, 23, 15, 0, TimeSpan.Zero),
            EndedAtUtc = new DateTimeOffset(2026, 12, 6, 23, 45, 0, TimeSpan.Zero),
            ActiveSeconds = 1800,
            Source = WatchtimeSources.Live
        }, CancellationToken.None);

        var result = await service.GetReportAsync(user, null, days: 2, null, null, null, null, utcOffsetMinutes: 60, CancellationToken.None);
        Assert.Equal(WatchtimeOperationStatus.Ok, result.Status);
        Assert.Equal("UTC+01:00", result.Value!.TimeZone);
        Assert.Equal("2026-12-07", result.Value.ToDate);
        var dec7 = Assert.Single(result.Value.Daily, d => d.Date == "2026-12-07");
        Assert.Equal(1800, dec7.MovieSeconds);
    }

    [Fact]
    public async Task GetTopItems_RollsUpEpisodesToSeries_AndEnforcesLibraryVisibility()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration());
        var service = new WatchtimeService(_userManager.Object, _libraryManager.Object, _store, _prefsStore, config, _liveProvider, clock);

        var user = UserFactory.CreateUser("Alice");
        var visibleSeries = new Series { Id = Guid.NewGuid(), Name = "Severance", ProductionYear = 2022 };
        var hiddenMovie = new Movie { Id = Guid.NewGuid(), Name = "Restricted Film" };

        await _store.UpsertSessionAsync(new WatchtimeSessionRecord
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            ItemId = Guid.NewGuid(),
            ItemName = "S01E01",
            ItemType = "Episode",
            SeriesId = visibleSeries.Id,
            SeriesName = visibleSeries.Name,
            StartedAtUtc = clock.GetUtcNow().AddHours(-4),
            EndedAtUtc = clock.GetUtcNow().AddHours(-3),
            ActiveSeconds = 3000
        }, CancellationToken.None);

        await _store.UpsertSessionAsync(new WatchtimeSessionRecord
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            ItemId = Guid.NewGuid(),
            ItemName = "S01E02",
            ItemType = "Episode",
            SeriesId = visibleSeries.Id,
            SeriesName = visibleSeries.Name,
            StartedAtUtc = clock.GetUtcNow().AddHours(-2),
            EndedAtUtc = clock.GetUtcNow().AddHours(-1),
            ActiveSeconds = 2400
        }, CancellationToken.None);

        await _store.UpsertSessionAsync(new WatchtimeSessionRecord
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            ItemId = hiddenMovie.Id,
            ItemName = hiddenMovie.Name,
            ItemType = "Movie",
            StartedAtUtc = clock.GetUtcNow().AddHours(-5),
            EndedAtUtc = clock.GetUtcNow().AddHours(-3),
            ActiveSeconds = 7200
        }, CancellationToken.None);

        // Library returns only visibleSeries (hiddenMovie blocked by parental control / library access)
        _libraryManager
            .Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == user)))
            .Returns([visibleSeries]);

        var result = await service.GetTopItemsAsync(user, null, days: 30, limit: 10, null, rollupSeries: true, rollupAlbums: false, CancellationToken.None);
        Assert.Equal(WatchtimeOperationStatus.Ok, result.Status);
        var top = Assert.Single(result.Value!);
        Assert.Equal(visibleSeries.Id, top.ItemId);
        Assert.Equal("Severance", top.Name);
        Assert.Equal(5400, top.TotalSeconds);
        Assert.Equal(1.5, top.TotalHours);
        Assert.Equal(2, top.SessionCount);
    }

    [Fact]
    public async Task Preferences_UpdateAndRespectAdminDisableFlag()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration { EnableTracking = true, AllowUserPrivacyOverrides = true });
        var service = new WatchtimeService(_userManager.Object, _libraryManager.Object, _store, _prefsStore, config, _liveProvider, clock);

        var user = UserFactory.CreateUser("Alice");
        var initial = await service.GetUserPreferencesAsync(user, CancellationToken.None);
        Assert.True(initial.TrackingEnabled);
        Assert.True(initial.CanOverride);
        Assert.True(initial.UsingServerDefaults);

        var updated = await service.UpdateUserPreferencesAsync(user, new UpdateUserWatchtimePreferencesRequestDto { TrackingEnabled = false }, CancellationToken.None);
        Assert.Equal(WatchtimeOperationStatus.Ok, updated.Status);
        Assert.False(updated.Value!.TrackingEnabled);
        Assert.False(updated.Value.UsingServerDefaults);

        config.Current = new PluginConfiguration { EnableTracking = true, AllowUserPrivacyOverrides = false };
        var blocked = await service.UpdateUserPreferencesAsync(user, new UpdateUserWatchtimePreferencesRequestDto { TrackingEnabled = true }, CancellationToken.None);
        Assert.Equal(WatchtimeOperationStatus.Forbidden, blocked.Status);
    }
}
