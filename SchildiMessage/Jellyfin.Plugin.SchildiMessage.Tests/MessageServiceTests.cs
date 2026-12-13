using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiMessage.Configuration;
using Jellyfin.Plugin.SchildiMessage.Models;
using Jellyfin.Plugin.SchildiMessage.Services;
using Jellyfin.Plugin.SchildiMessage.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiMessage.Tests;

public sealed class MessageServiceTests
{
    private readonly DateTimeOffset _startUtc = new(2026, 12, 13, 18, 0, 0, TimeSpan.Zero);

    private (
        MessageService Service,
        Mock<IUserManager> UserManager,
        Mock<ILibraryManager> LibraryManager,
        Mock<IServerApplicationHost> AppHost,
        RecordingNotificationDispatcher Dispatcher,
        StaticConfigProvider ConfigProvider,
        FakeTimeProvider TimeProvider,
        TempDataPathProvider PathProvider
    ) CreateSut(PluginConfiguration? config = null)
    {
        var path = new TempDataPathProvider();
        var userManager = new Mock<IUserManager>();
        var libraryManager = new Mock<ILibraryManager>();
        var appHost = new Mock<IServerApplicationHost>();
        appHost.SetupGet(h => h.SystemId).Returns("server-abc-123");
        appHost.SetupGet(h => h.FriendlyName).Returns("Findus Kino");

        userManager
            .Setup(m => m.GetUserDto(It.IsAny<User>(), It.IsAny<string?>()))
            .Returns((User u, string? _) => new UserDto { Id = u.Id, Name = u.Username, PrimaryImageTag = $"tag-{u.Username}" });

        var messageStore = new JsonMessageStore(path, NullLogger<JsonMessageStore>.Instance);
        var shareStore = new JsonShareLinkStore(path, NullLogger<JsonShareLinkStore>.Instance);
        var prefsStore = new JsonMessagePreferencesStore(path, NullLogger<JsonMessagePreferencesStore>.Instance);
        var configProvider = new StaticConfigProvider(config ?? new PluginConfiguration());
        var dispatcher = new RecordingNotificationDispatcher();
        var timeProvider = new FakeTimeProvider(_startUtc);

        var service = new MessageService(
            userManager.Object,
            libraryManager.Object,
            appHost.Object,
            messageStore,
            shareStore,
            prefsStore,
            configProvider,
            dispatcher,
            timeProvider);

        return (service, userManager, libraryManager, appHost, dispatcher, configProvider, timeProvider, path);
    }

    [Fact]
    public void GetPluginInfo_ReturnsServerIdentityAndNormalizedPublicUrl()
    {
        var (service, _, _, _, _, _, _, path) = CreateSut(new PluginConfiguration
        {
            PublicBaseUrl = "https://kino.example.com/",
            MaxMessageLength = 750
        });
        using var _ = path;

        var info = service.GetPluginInfo();
        Assert.Equal("SchildiMessage", info.PluginName);
        Assert.Equal("server-abc-123", info.ServerId);
        Assert.Equal("Findus Kino", info.ServerName);
        Assert.Equal("https://kino.example.com", info.PublicBaseUrl);
        Assert.Equal(750, info.MaxMessageLength);
        Assert.True(info.DirectMessagesEnabled);
        Assert.True(info.ShareLinksEnabled);
    }

    [Fact]
    public async Task GetRecipients_FiltersSelfDisabledHiddenOptOutAndRestrictedItems()
    {
        var (service, userManager, libraryManager, _, _, _, _, path) = CreateSut(new PluginConfiguration
        {
            ExcludeHiddenUsers = true
        });
        using var _ = path;

        var alice = TestFactories.CreateUser("Alice");
        var bob = TestFactories.CreateUser("Bob");
        var kid = TestFactories.CreateUser("Kid");
        var disabled = TestFactories.CreateUser("Disabled", isDisabled: true);
        var hidden = TestFactories.CreateUser("Hidden", isHidden: true);
        var optedOut = TestFactories.CreateUser("OptOut");

        userManager.Setup(m => m.GetUsers()).Returns([alice, bob, kid, disabled, hidden, optedOut]);

        var movie = TestFactories.CreateMovie("Alien");
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, alice)).Returns(movie);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, bob)).Returns(movie);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, optedOut)).Returns(movie);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, kid)).Returns((BaseItem?)null); // Parental control

        await service.UpdateUserPreferencesAsync(
            optedOut,
            new UpdateMessageUserPreferencesRequestDto { AcceptMessages = false },
            CancellationToken.None);

        var result = await service.GetRecipientsAsync(alice, movie.Id, CancellationToken.None);
        Assert.Equal(MessageOperationStatus.Ok, result.Status);
        Assert.Single(result.Value!);
        Assert.Equal(bob.Id, result.Value![0].UserId);
        Assert.Equal("tag-Bob", result.Value[0].PrimaryImageTag);
    }

    [Fact]
    public async Task SendMessage_DeliversWithTimestamp_SkipsRestrictedUser_AndRespectsLiveNotificationPref()
    {
        var (service, userManager, libraryManager, _, dispatcher, _, _, path) = CreateSut();
        using var _ = path;

        var alice = TestFactories.CreateUser("Alice");
        var bob = TestFactories.CreateUser("Bob");
        var carol = TestFactories.CreateUser("Carol");
        var kid = TestFactories.CreateUser("Kid");
        userManager.Setup(m => m.GetUsers()).Returns([alice, bob, carol, kid]);

        var seriesId = Guid.NewGuid();
        var episode = TestFactories.CreateEpisode("Dark", seriesId, 1, 3, "Gestern und heute", runtimeMinutes: 50);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(episode.Id, alice)).Returns(episode);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(episode.Id, bob)).Returns(episode);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(episode.Id, carol)).Returns(episode);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(episode.Id, kid)).Returns((BaseItem?)null);

        // Carol disables live session notifications, still accepts messages.
        await service.UpdateUserPreferencesAsync(
            carol,
            new UpdateMessageUserPreferencesRequestDto { ReceiveLiveNotifications = false },
            CancellationToken.None);

        var ticks = TimeSpan.FromMinutes(18).Ticks;
        var sendResult = await service.SendMessageAsync(
            alice,
            new SendMessageRequestDto
            {
                ItemId = episode.Id,
                RecipientUserIds = [bob.Id, carol.Id, kid.Id],
                Text = "  Achte auf die Szene im Wald!  ",
                IsSpoiler = true,
                StartPositionTicks = ticks
            },
            CancellationToken.None);

        Assert.Equal(MessageOperationStatus.Ok, sendResult.Status);
        Assert.Equal(2, sendResult.Value!.Messages.Count);
        Assert.Single(sendResult.Value.SkippedRecipientUserIds);
        Assert.Equal(kid.Id, sendResult.Value.SkippedRecipientUserIds[0]);

        var bobMessage = sendResult.Value.Messages.Single(m => m.Recipient.UserId == bob.Id);
        Assert.Equal("Achte auf die Szene im Wald!", bobMessage.Text);
        Assert.True(bobMessage.IsSpoiler);
        Assert.Equal(ticks, bobMessage.StartPositionTicks);
        Assert.Equal("Dark", bobMessage.Item.SeriesName);
        Assert.Equal(1, bobMessage.Item.SeasonNumber);
        Assert.Equal(3, bobMessage.Item.EpisodeNumber);

        // Only Bob received a live notification (Carol opted out).
        Assert.Single(dispatcher.SentNotifications);
        Assert.Equal(bob.Id, dispatcher.SentNotifications[0].Recipient.UserId);

        // Inbox & mark read
        var bobInbox = await service.GetInboxAsync(bob, unreadOnly: false, 0, 20, CancellationToken.None);
        Assert.Equal(1, bobInbox.TotalRecordCount);
        Assert.Equal(1, bobInbox.UnreadCount);

        var readRes = await service.MarkReadAsync(bob, bobMessage.Id, CancellationToken.None);
        Assert.Equal(MessageOperationStatus.Ok, readRes.Status);
        Assert.True(readRes.Value!.IsRead);

        var bobUnread = await service.GetInboxAsync(bob, unreadOnly: true, 0, 20, CancellationToken.None);
        Assert.Empty(bobUnread.Items);
        Assert.Equal(0, bobUnread.UnreadCount);
    }

    [Fact]
    public async Task DeleteMessage_RecipientHidesOnlyOwnInbox_SenderRecallsForBoth()
    {
        var (service, userManager, libraryManager, _, _, _, _, path) = CreateSut();
        using var _ = path;

        var alice = TestFactories.CreateUser("Alice");
        var bob = TestFactories.CreateUser("Bob");
        var mallory = TestFactories.CreateUser("Mallory");
        userManager.Setup(m => m.GetUsers()).Returns([alice, bob, mallory]);

        var movie = TestFactories.CreateMovie("Inception");
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, It.IsAny<User>())).Returns(movie);

        var sent1 = (await service.SendMessageAsync(alice, new SendMessageRequestDto
        {
            ItemId = movie.Id,
            RecipientUserIds = [bob.Id],
            Text = "First"
        }, CancellationToken.None)).Value!.Messages[0];

        var sent2 = (await service.SendMessageAsync(alice, new SendMessageRequestDto
        {
            ItemId = movie.Id,
            RecipientUserIds = [bob.Id],
            Text = "Second"
        }, CancellationToken.None)).Value!.Messages[0];

        // Unrelated user cannot delete.
        var forbidden = await service.DeleteMessageAsync(mallory, sent1.Id, CancellationToken.None);
        Assert.Equal(MessageOperationStatus.Forbidden, forbidden.Status);

        // Bob hides sent1 from his inbox; Alice still sees it in Sent.
        Assert.Equal(MessageOperationStatus.Ok, (await service.DeleteMessageAsync(bob, sent1.Id, CancellationToken.None)).Status);
        Assert.Single((await service.GetInboxAsync(bob, false, 0, 20, CancellationToken.None)).Items);
        Assert.Equal(2, (await service.GetSentAsync(alice, 0, 20, CancellationToken.None)).TotalRecordCount);

        // Alice recalls sent2 -> disappears for both.
        Assert.Equal(MessageOperationStatus.Ok, (await service.DeleteMessageAsync(alice, sent2.Id, CancellationToken.None)).Status);
        Assert.Empty((await service.GetInboxAsync(bob, false, 0, 20, CancellationToken.None)).Items);
        Assert.Single((await service.GetSentAsync(alice, 0, 20, CancellationToken.None)).Items);
    }

    [Fact]
    public async Task ShareLinks_CreateResolveEnforceParentalControlsExpirationAndRevocation()
    {
        var (service, userManager, libraryManager, _, _, _, timeProvider, path) = CreateSut(new PluginConfiguration
        {
            PublicBaseUrl = "https://watch.example.org"
        });
        using var _ = path;

        var alice = TestFactories.CreateUser("Alice");
        var bob = TestFactories.CreateUser("Bob");
        var kid = TestFactories.CreateUser("Kid");
        var admin = TestFactories.CreateUser("Admin", isAdmin: true);
        userManager.Setup(m => m.GetUsers()).Returns([alice, bob, kid, admin]);

        var movie = TestFactories.CreateMovie("Interstellar", 2014, runtimeMinutes: 169);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, alice)).Returns(movie);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, bob)).Returns(movie);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, kid)).Returns((BaseItem?)null);

        var createdRes = await service.CreateShareLinkAsync(
            alice,
            new CreateShareLinkRequestDto
            {
                ItemId = movie.Id,
                Text = "Die Docking-Szene!",
                StartPositionTicks = TimeSpan.FromMinutes(130).Ticks,
                ExpiresInDays = 7
            },
            requestBaseUrl: "http://192.168.1.50:8096",
            CancellationToken.None);

        Assert.Equal(MessageOperationStatus.Ok, createdRes.Status);
        var share = createdRes.Value!;
        Assert.Equal(10, share.Code.Length);
        Assert.Equal($"https://watch.example.org/SchildiMessage/s/{share.Code}", share.PublicUrl);
        Assert.Equal($"schildi://share/{share.Code}?serverId=server-abc-123", share.AppUri);
        Assert.Equal($"/web/#/details?id={movie.Id:N}&serverId=server-abc-123", share.WebPath);

        // Bob resolves share and sees note + timestamp.
        var bobResolve = await service.ResolveShareLinkAsync(bob, share.Code, null, CancellationToken.None);
        Assert.Equal(MessageOperationStatus.Ok, bobResolve.Status);
        Assert.Equal("Die Docking-Szene!", bobResolve.Value!.Text);
        Assert.Equal(TimeSpan.FromMinutes(130).Ticks, bobResolve.Value.StartPositionTicks);
        Assert.False(bobResolve.Value.CanDelete);

        // Kid cannot resolve share due to Jellyfin parental control check.
        var kidResolve = await service.ResolveShareLinkAsync(kid, share.Code, null, CancellationToken.None);
        Assert.Equal(MessageOperationStatus.NotFound, kidResolve.Status);

        // Anonymous bridge never leaks title or note.
        var bridge = await service.GetShareBridgeAsync(share.Code, CancellationToken.None);
        Assert.NotNull(bridge);
        Assert.Equal(movie.Id, bridge!.ItemId);
        Assert.Equal("Findus Kino", bridge.ServerName);

        // Non-creator Bob cannot revoke; Admin can.
        Assert.Equal(MessageOperationStatus.Forbidden, (await service.RevokeShareLinkAsync(bob, share.Code, CancellationToken.None)).Status);
        Assert.Equal(MessageOperationStatus.Ok, (await service.RevokeShareLinkAsync(admin, share.Code, CancellationToken.None)).Status);
        Assert.Null(await service.GetShareBridgeAsync(share.Code, CancellationToken.None));

        // Expiration test
        var expiring = (await service.CreateShareLinkAsync(
            alice,
            new CreateShareLinkRequestDto { ItemId = movie.Id, ExpiresInDays = 1 },
            requestBaseUrl: "https://fallback.example.org",
            CancellationToken.None)).Value!;

        timeProvider.Advance(TimeSpan.FromDays(2));
        Assert.Null(await service.GetShareBridgeAsync(expiring.Code, CancellationToken.None));
        Assert.Equal(MessageOperationStatus.NotFound, (await service.ResolveShareLinkAsync(bob, expiring.Code, null, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task SendMessage_ClampsTimestampBeyondRuntimeAndRejectsNegativeTicks()
    {
        var (service, userManager, libraryManager, _, _, _, _, path) = CreateSut();
        using var _ = path;

        var alice = TestFactories.CreateUser("Alice");
        var bob = TestFactories.CreateUser("Bob");
        userManager.Setup(m => m.GetUsers()).Returns([alice, bob]);

        var movie = TestFactories.CreateMovie("Short", runtimeMinutes: 10);
        libraryManager.Setup(l => l.GetItemById<BaseItem>(movie.Id, It.IsAny<User>())).Returns(movie);

        var neg = await service.SendMessageAsync(alice, new SendMessageRequestDto
        {
            ItemId = movie.Id,
            RecipientUserIds = [bob.Id],
            StartPositionTicks = -5
        }, CancellationToken.None);
        Assert.Equal(MessageOperationStatus.BadRequest, neg.Status);

        var clamped = await service.SendMessageAsync(alice, new SendMessageRequestDto
        {
            ItemId = movie.Id,
            RecipientUserIds = [bob.Id],
            StartPositionTicks = TimeSpan.FromMinutes(99).Ticks
        }, CancellationToken.None);
        Assert.Equal(MessageOperationStatus.Ok, clamped.Status);
        Assert.Equal(movie.RunTimeTicks, clamped.Value!.Messages[0].StartPositionTicks);
    }
}
