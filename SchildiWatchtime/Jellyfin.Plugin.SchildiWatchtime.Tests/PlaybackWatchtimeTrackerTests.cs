using Jellyfin.Plugin.SchildiWatchtime.Configuration;
using Jellyfin.Plugin.SchildiWatchtime.Services;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiWatchtime.Tests;

public sealed class PlaybackWatchtimeTrackerTests : IDisposable
{
    private readonly TempDataPathProvider _tempPath = new();
    private readonly JsonWatchtimeStore _store;
    private readonly JsonWatchtimePreferencesStore _prefsStore;
    private readonly Mock<ISessionManager> _sessionManager = new();

    public PlaybackWatchtimeTrackerTests()
    {
        _store = new JsonWatchtimeStore(_tempPath, NullLogger<JsonWatchtimeStore>.Instance);
        _prefsStore = new JsonWatchtimePreferencesStore(_tempPath, NullLogger<JsonWatchtimePreferencesStore>.Instance);
        _sessionManager.Setup(s => s.Sessions).Returns([]);
    }

    public void Dispose()
    {
        _store.Dispose();
        _prefsStore.Dispose();
        _tempPath.Dispose();
    }

    [Fact]
    public async Task TracksActiveTime_ExcludesPauses_AndPersistsSessionOnStop()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 18, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration { MinPlaybackSeconds = 5, MaxProgressGapSeconds = 60 });
        using var tracker = new PlaybackWatchtimeTracker(_sessionManager.Object, _store, _prefsStore, config, NullLogger<PlaybackWatchtimeTracker>.Instance, clock);

        var user = UserFactory.CreateUser("Alice");
        var movie = new Movie { Id = Guid.NewGuid(), Name = "Inception" };

        await tracker.HandlePlaybackStartAsync(new PlaybackStartEventArgs
        {
            Item = movie,
            Users = [user],
            DeviceId = "iphone-1",
            ClientName = "Schildi",
            DeviceName = "iPhone",
            PlaySessionId = "ps-1"
        });

        // Watch 20 seconds
        clock.Advance(TimeSpan.FromSeconds(20));
        await tracker.HandlePlaybackProgressAsync(new PlaybackProgressEventArgs
        {
            Item = movie,
            Users = [user],
            DeviceId = "iphone-1",
            PlaySessionId = "ps-1",
            IsPaused = false
        });

        // Pause after 10 more seconds (total active = 30s)
        clock.Advance(TimeSpan.FromSeconds(10));
        await tracker.HandlePlaybackProgressAsync(new PlaybackProgressEventArgs
        {
            Item = movie,
            Users = [user],
            DeviceId = "iphone-1",
            PlaySessionId = "ps-1",
            IsPaused = true
        });

        // Paused for 15 minutes — MUST NOT be counted
        clock.Advance(TimeSpan.FromMinutes(15));
        await tracker.HandlePlaybackProgressAsync(new PlaybackProgressEventArgs
        {
            Item = movie,
            Users = [user],
            DeviceId = "iphone-1",
            PlaySessionId = "ps-1",
            IsPaused = false
        });

        // Watch 15 more seconds and stop (total active = 45s)
        clock.Advance(TimeSpan.FromSeconds(15));
        await tracker.HandlePlaybackStoppedAsync(new PlaybackStopEventArgs
        {
            Item = movie,
            Users = [user],
            DeviceId = "iphone-1",
            PlaySessionId = "ps-1",
            PlayedToCompletion = true
        });

        var buckets = await _store.GetDailyBucketsAsync(user.Id, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 6), CancellationToken.None);
        var bucket = Assert.Single(buckets);
        Assert.Equal("Movie", bucket.ItemType);
        Assert.Equal(45, bucket.Seconds);
        Assert.Equal(1, bucket.SessionCount);

        var sessions = await _store.GetSessionsAsync(user.Id, null, null, CancellationToken.None);
        var session = Assert.Single(sessions);
        Assert.Equal(45, session.ActiveSeconds);
        Assert.True(session.Completed);
        Assert.Equal("Schildi", session.ClientName);
    }

    [Fact]
    public async Task SplitsPlaybackAcrossUtcMidnight_AndClampsOversizedGaps()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 23, 59, 20, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration { MinPlaybackSeconds = 5, MaxProgressGapSeconds = 60 });
        using var tracker = new PlaybackWatchtimeTracker(_sessionManager.Object, _store, _prefsStore, config, NullLogger<PlaybackWatchtimeTracker>.Instance, clock);

        var user = UserFactory.CreateUser("Bob");
        var episode = new Episode { Id = Guid.NewGuid(), Name = "Pilot", SeriesId = Guid.NewGuid(), SeriesName = "Andor" };

        await tracker.HandlePlaybackStartAsync(new PlaybackStartEventArgs
        {
            Item = episode,
            Users = [user],
            DeviceId = "atv-1",
            PlaySessionId = "ps-mid"
        });

        // 50 seconds later -> 2026-12-07 00:00:10Z -> 40s on Dec 6, 10s on Dec 7
        clock.Advance(TimeSpan.FromSeconds(50));
        await tracker.HandlePlaybackProgressAsync(new PlaybackProgressEventArgs
        {
            Item = episode,
            Users = [user],
            DeviceId = "atv-1",
            PlaySessionId = "ps-mid"
        });

        // Simulate 10-minute network outage -> clamped to MaxProgressGapSeconds (60s) on Dec 7
        clock.Advance(TimeSpan.FromMinutes(10));
        await tracker.HandlePlaybackStoppedAsync(new PlaybackStopEventArgs
        {
            Item = episode,
            Users = [user],
            DeviceId = "atv-1",
            PlaySessionId = "ps-mid"
        });

        var buckets = await _store.GetDailyBucketsAsync(user.Id, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 7), CancellationToken.None);
        Assert.Equal(2, buckets.Count);

        var dec6 = Assert.Single(buckets, b => b.Date == "2026-12-06");
        var dec7 = Assert.Single(buckets, b => b.Date == "2026-12-07");
        Assert.Equal(40, dec6.Seconds);
        Assert.Equal(1, dec6.SessionCount);
        Assert.Equal(70, dec7.Seconds); // 10s + clamped 60s
        Assert.Equal(0, dec7.SessionCount);
    }

    [Fact]
    public async Task IgnoresShortAccidentalClicks_AndExcludedItemTypes()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration { MinPlaybackSeconds = 10, ExcludedItemTypes = "Trailer" });
        using var tracker = new PlaybackWatchtimeTracker(_sessionManager.Object, _store, _prefsStore, config, NullLogger<PlaybackWatchtimeTracker>.Instance, clock);

        var user = UserFactory.CreateUser("Clara");
        var movie = new Movie { Id = Guid.NewGuid(), Name = "ShortTap" };
        var trailer = new Trailer { Id = Guid.NewGuid(), Name = "Movie Trailer" };

        await tracker.HandlePlaybackStartAsync(new PlaybackStartEventArgs { Item = movie, Users = [user], DeviceId = "d1" });
        clock.Advance(TimeSpan.FromSeconds(4));
        await tracker.HandlePlaybackStoppedAsync(new PlaybackStopEventArgs { Item = movie, Users = [user], DeviceId = "d1" });

        await tracker.HandlePlaybackStartAsync(new PlaybackStartEventArgs { Item = trailer, Users = [user], DeviceId = "d1" });
        clock.Advance(TimeSpan.FromSeconds(40));
        await tracker.HandlePlaybackStoppedAsync(new PlaybackStopEventArgs { Item = trailer, Users = [user], DeviceId = "d1" });

        var buckets = await _store.GetDailyBucketsAsync(user.Id, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 6), CancellationToken.None);
        Assert.Empty(buckets);
    }

    [Fact]
    public async Task HandlesNullPlaySessionId_TrackSwitchWithoutStop_AndStaleSweep()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 14, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration { MinPlaybackSeconds = 5, SessionTimeoutSeconds = 90 });
        using var tracker = new PlaybackWatchtimeTracker(_sessionManager.Object, _store, _prefsStore, config, NullLogger<PlaybackWatchtimeTracker>.Instance, clock);

        var user = UserFactory.CreateUser("Dana");
        var track1 = new Audio { Id = Guid.NewGuid(), Name = "Track 1", Album = "Album A", ParentId = Guid.NewGuid() };
        var track2 = new Audio { Id = Guid.NewGuid(), Name = "Track 2", Album = "Album A", ParentId = track1.ParentId };

        // Start track 1 with null PlaySessionId (like SchildiAudio/MusicPlayer.swift)
        await tracker.HandlePlaybackStartAsync(new PlaybackStartEventArgs { Item = track1, Users = [user], DeviceId = "music-dev", PlaySessionId = null });
        clock.Advance(TimeSpan.FromSeconds(25));

        // Switch straight to track 2 without PlaybackStopped for track 1 -> track 1 must auto-finalize with 25s
        await tracker.HandlePlaybackStartAsync(new PlaybackStartEventArgs { Item = track2, Users = [user], DeviceId = "music-dev", PlaySessionId = null });
        clock.Advance(TimeSpan.FromSeconds(30));
        await tracker.HandlePlaybackProgressAsync(new PlaybackProgressEventArgs { Item = track2, Users = [user], DeviceId = "music-dev", PlaySessionId = null });

        // Live unflushed delta for track 2 is visible before sweep
        var liveDeltas = tracker.GetUnflushedDeltas(user.Id);
        Assert.Equal(30, liveDeltas.Sum(d => d.AddedSeconds));

        // Client crashes without sending Stopped -> advance beyond timeout and sweep
        clock.Advance(TimeSpan.FromSeconds(100));
        var swept = await tracker.SweepStaleSessionsAsync();
        Assert.Equal(1, swept);
        Assert.Equal(0, tracker.ActiveTrackerCount);

        var buckets = await _store.GetDailyBucketsAsync(user.Id, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 6), CancellationToken.None);
        var bucket = Assert.Single(buckets);
        Assert.Equal("Audio", bucket.ItemType);
        Assert.Equal(55, bucket.Seconds); // 25s (track 1) + 30s (track 2), NO idle 100s added
        Assert.Equal(2, bucket.SessionCount);
    }

    [Fact]
    public async Task RespectsAdditionalUsersAndUserPrivacyOptOut()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 6, 20, 0, 0, TimeSpan.Zero));
        var config = new StaticConfigProvider(new PluginConfiguration
        {
            MinPlaybackSeconds = 5,
            TrackAdditionalUsers = true,
            AllowUserPrivacyOverrides = true
        });
        using var tracker = new PlaybackWatchtimeTracker(_sessionManager.Object, _store, _prefsStore, config, NullLogger<PlaybackWatchtimeTracker>.Instance, clock);

        var alice = UserFactory.CreateUser("Alice");
        var bob = UserFactory.CreateUser("Bob");
        var optedOut = UserFactory.CreateUser("PrivateUser");
        await _prefsStore.SetAsync(optedOut.Id, new WatchtimeUserPreferencesRecord { TrackingEnabled = false }, CancellationToken.None);

        var movie = new Movie { Id = Guid.NewGuid(), Name = "Family Movie" };

        await tracker.HandlePlaybackStartAsync(new PlaybackStartEventArgs
        {
            Item = movie,
            Users = [alice, bob, optedOut],
            DeviceId = "living-room",
            PlaySessionId = "party-1"
        });

        clock.Advance(TimeSpan.FromSeconds(40));
        await tracker.HandlePlaybackStoppedAsync(new PlaybackStopEventArgs
        {
            Item = movie,
            Users = [alice, bob, optedOut],
            DeviceId = "living-room",
            PlaySessionId = "party-1"
        });

        var aliceBuckets = await _store.GetDailyBucketsAsync(alice.Id, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 6), CancellationToken.None);
        var bobBuckets = await _store.GetDailyBucketsAsync(bob.Id, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 6), CancellationToken.None);
        var privateBuckets = await _store.GetDailyBucketsAsync(optedOut.Id, new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 6), CancellationToken.None);

        Assert.Equal(40, Assert.Single(aliceBuckets).Seconds);
        Assert.Equal(40, Assert.Single(bobBuckets).Seconds);
        Assert.Empty(privateBuckets);
    }
}
