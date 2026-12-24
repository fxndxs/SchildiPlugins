using Jellyfin.Plugin.SchildiConnect.Configuration;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using Jellyfin.Plugin.SchildiConnect.Storage;
using Jellyfin.Plugin.SchildiConnect.Tasks;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiConnect.Tests;

public sealed class RadarAndMaintenanceTests
{
    [Fact]
    public async Task RadarService_BundlesMultipleNewEpisodesIntoSingleFeedEntry()
    {
        using var path = new TempDataPathProvider();
        using var msgStore = new JsonMessageStore(path);
        using var radarStore = new JsonRadarStore(path);
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 20, 0, 0, TimeSpan.Zero));
        var cfg = new StaticConfigProvider(new PluginConfiguration { RadarWebhookUrl = "https://ntfy.example.com/test" });
        var dispatcher = new RecordingNotificationDispatcher();

        var lisa = TestFactories.CreateUser("Lisa");
        var series = new Series { Id = Guid.NewGuid(), Name = "Dark" };
        var ep1 = TestFactories.CreateEpisode("Dark", series.Id, 2, 1, "Anfänge und Enden");
        var ep2 = TestFactories.CreateEpisode("Dark", series.Id, 2, 2, "Dunkle Materie");

        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUsers()).Returns([lisa]);
        users.Setup(u => u.GetUserById(lisa.Id)).Returns(lisa);

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById(series.Id)).Returns(series);
        library.Setup(l => l.GetItemById<BaseItem>(series.Id, lisa)).Returns(series);
        library.Setup(l => l.GetItemById<BaseItem>(ep1.Id, lisa)).Returns(ep1);
        library.Setup(l => l.GetItemById<BaseItem>(ep2.Id, lisa)).Returns(ep2);

        var host = new Mock<IServerApplicationHost>();
        host.Setup(h => h.SystemId).Returns("srv-1");
        host.Setup(h => h.FriendlyName).Returns("Kino");

        var msgSvc = new MessageService(users.Object, library.Object, host.Object, msgStore, cfg, dispatcher, time);
        var radarSvc = new RadarService(users.Object, library.Object, radarStore, msgSvc, cfg, dispatcher, time);

        var sub = await radarSvc.CreateSubscriptionAsync(lisa, new CreateRadarSubscriptionRequest
        {
            Kind = "Series",
            TargetId = series.Id
        }, CancellationToken.None);
        Assert.Equal(ConnectOperationStatus.Ok, sub.Status);
        Assert.Equal("Dark", sub.Value!.TargetName);

        await radarSvc.OnItemAddedAsync(ep1, CancellationToken.None);
        time.Advance(TimeSpan.FromMinutes(2));
        await radarSvc.OnItemAddedAsync(ep2, CancellationToken.None);

        var feed = await radarSvc.GetFeedAsync(lisa, unreadOnly: false, limit: 20, CancellationToken.None);
        Assert.Equal(ConnectOperationStatus.Ok, feed.Status);
        Assert.Single(feed.Value!.Items);
        Assert.Equal(2, feed.Value.Items[0].BundledCount);
        Assert.Contains("2 Folgen neu", feed.Value.Items[0].Headline);
        Assert.Empty(feed.Value.Items[0].LockableItemIds);
        cfg.Current.ReleaseManagerUserIds = [lisa.Id];
        feed = await radarSvc.GetFeedAsync(lisa, unreadOnly: false, limit: 20, CancellationToken.None);
        Assert.Equal([ep1.Id, ep2.Id], feed.Value!.Items[0].LockableItemIds);
        Assert.Single(dispatcher.Webhooks); // Fired once on bundle creation, not spammed per episode
    }

    [Fact]
    public async Task MaintenanceTask_PrunesExpiredDataCleanly()
    {
        using var path = new TempDataPathProvider();
        using var msgStore = new JsonMessageStore(path);
        using var voteStore = new JsonVoteStore(path);
        using var deskStore = new JsonDeskStore(path);
        using var radarStore = new JsonRadarStore(path);
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero));
        var cfg = new StaticConfigProvider(new PluginConfiguration { RetentionDays = 30 });

        await msgStore.AddShareAsync(new ShareLinkRecord
        {
            Code = "expired123",
            ItemId = Guid.NewGuid(),
            CreatorUserId = Guid.NewGuid(),
            CreatedAtUtc = time.GetUtcNow().AddDays(-10),
            ExpiresAtUtc = time.GetUtcNow().AddDays(-1)
        }, CancellationToken.None);

        var task = new ConnectMaintenanceTask(msgStore, voteStore, deskStore, radarStore, cfg, time);
        await task.ExecuteAsync(new Progress<double>(), CancellationToken.None);

        Assert.Null(await msgStore.GetShareAsync("expired123", CancellationToken.None));
    }
}
