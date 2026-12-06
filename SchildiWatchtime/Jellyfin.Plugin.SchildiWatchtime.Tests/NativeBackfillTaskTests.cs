using Jellyfin.Plugin.SchildiWatchtime.Configuration;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using Jellyfin.Plugin.SchildiWatchtime.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiWatchtime.Tests;

public sealed class NativeBackfillTaskTests : IDisposable
{
    private readonly TempDataPathProvider _tempPath = new();
    private readonly JsonWatchtimeStore _store;
    private readonly JsonWatchtimePreferencesStore _prefsStore;

    public NativeBackfillTaskTests()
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
    public async Task BackfillsPlayedAndResumableItems_SkipsExcludedTypesAndOptedOutUsers()
    {
        var alice = UserFactory.CreateUser("Alice");
        var optedOut = UserFactory.CreateUser("Private");
        await _prefsStore.SetAsync(optedOut.Id, new WatchtimeUserPreferencesRecord { TrackingEnabled = false }, CancellationToken.None);

        var playedMovie = new Movie { Id = Guid.NewGuid(), Name = "Arrival", RunTimeTicks = TimeSpan.FromMinutes(116).Ticks };
        var partialMovie = new Movie { Id = Guid.NewGuid(), Name = "Half Watched", RunTimeTicks = TimeSpan.FromMinutes(120).Ticks };
        var trailer = new Trailer { Id = Guid.NewGuid(), Name = "Trailer", RunTimeTicks = TimeSpan.FromMinutes(2).Ticks };

        var userManager = new Mock<IUserManager>();
        userManager.Setup(m => m.GetUsers()).Returns([alice, optedOut]);

        var libraryManager = new Mock<ILibraryManager>();
        libraryManager
            .Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == alice && q.IsPlayed == true)))
            .Returns([playedMovie, trailer]);
        libraryManager
            .Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == alice && q.IsResumable == true)))
            .Returns([partialMovie]);

        var userDataManager = new Mock<IUserDataManager>();
        userDataManager
            .Setup(m => m.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), alice))
            .Returns(new Dictionary<Guid, UserItemData>
            {
                [playedMovie.Id] = new UserItemData { Key = playedMovie.Id.ToString("N"), Played = true, PlayCount = 1, LastPlayedDate = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc) },
                [partialMovie.Id] = new UserItemData { Key = partialMovie.Id.ToString("N"), Played = false, PlaybackPositionTicks = TimeSpan.FromMinutes(45).Ticks, LastPlayedDate = new DateTime(2026, 12, 2, 21, 0, 0, DateTimeKind.Utc) },
                [trailer.Id] = new UserItemData { Key = trailer.Id.ToString("N"), Played = true, PlayCount = 1, LastPlayedDate = new DateTime(2026, 12, 1, 19, 0, 0, DateTimeKind.Utc) }
            });

        var config = new StaticConfigProvider(new PluginConfiguration { ExcludedItemTypes = "Trailer" });
        var task = new NativeBackfillTask(
            userManager.Object,
            libraryManager.Object,
            userDataManager.Object,
            _store,
            _prefsStore,
            config,
            NullLogger<NativeBackfillTask>.Instance);

        await task.ExecuteAsync(new Progress<double>(), CancellationToken.None);

        var buckets = await _store.GetDailyBucketsAsync(alice.Id, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2), CancellationToken.None);
        Assert.Equal(2, buckets.Count);
        Assert.Equal(116 * 60, Assert.Single(buckets, b => b.Date == "2026-12-01").BackfillSeconds);
        Assert.Equal(45 * 60, Assert.Single(buckets, b => b.Date == "2026-12-02").BackfillSeconds);
    }
}
