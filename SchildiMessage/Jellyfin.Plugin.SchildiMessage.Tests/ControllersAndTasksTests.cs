using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiMessage.Configuration;
using Jellyfin.Plugin.SchildiMessage.Controllers;
using Jellyfin.Plugin.SchildiMessage.Models;
using Jellyfin.Plugin.SchildiMessage.Services;
using Jellyfin.Plugin.SchildiMessage.Storage;
using Jellyfin.Plugin.SchildiMessage.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiMessage.Tests;

public sealed class ControllersAndTasksTests
{
    [Fact]
    public async Task ShareBridgeController_RendersPrivacyPreservingHtmlAndHandlesPathBase()
    {
        var itemId = Guid.NewGuid();
        var service = new Mock<IMessageService>();
        service
            .Setup(s => s.GetShareBridgeAsync("k9X2mP7qAB", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ShareBridgeViewModel
            {
                Code = "k9X2mP7qAB",
                ItemId = itemId,
                ServerId = "srv-42",
                ServerName = "Findus <Kino> & TV"
            });

        var controller = new ShareBridgeController(service.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        controller.HttpContext.Request.PathBase = new PathString("/jellyfin");

        var result = await controller.OpenShareBridge("k9X2mP7qAB", CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, result.StatusCode);
        Assert.Equal("text/html; charset=utf-8", result.ContentType);
        Assert.Equal("noindex, nofollow", controller.Response.Headers["X-Robots-Tag"].ToString());
        Assert.Contains("no-store", controller.Response.Headers.CacheControl.ToString());
        Assert.Contains("Findus &lt;Kino&gt; &amp; TV", result.Content);
        Assert.Contains("schildi://share/k9X2mP7qAB?serverId=srv-42", result.Content);
        Assert.Contains($"/jellyfin/web/#/details?id={itemId:N}&amp;serverId=srv-42", result.Content);
    }

    [Fact]
    public async Task ShareBridgeController_Returns404HtmlWhenShareMissingOrExpired()
    {
        var service = new Mock<IMessageService>();
        service.Setup(s => s.GetShareBridgeAsync("missing", It.IsAny<CancellationToken>()))
            .ReturnsAsync((ShareBridgeViewModel?)null);
        service.Setup(s => s.GetPluginInfo()).Returns(new MessagePluginInfoDto { ServerName = "HomeServer" });

        var controller = new ShareBridgeController(service.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.OpenShareBridge("missing", CancellationToken.None);
        Assert.Equal(StatusCodes.Status404NotFound, result.StatusCode);
        Assert.Contains("Link nicht mehr verfügbar", result.Content);
    }

    [Fact]
    public async Task MessageController_ReturnsUnauthorizedWithoutAuthAnd201OnCreate()
    {
        var alice = TestFactories.CreateUser("Alice");
        var service = new Mock<IMessageService>();
        var auth = new Mock<IAuthorizationContext>();
        var userManager = new Mock<IUserManager>();

        auth.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync((AuthorizationInfo)null!);

        var controller = new MessageController(service.Object, auth.Object, userManager.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var unauth = await controller.GetInbox();
        Assert.IsType<UnauthorizedResult>(unauth.Result);

        // Now simulate authenticated user + request host.
        auth.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync(new AuthorizationInfo { User = alice });
        controller.HttpContext.Request.Scheme = "https";
        controller.HttpContext.Request.Host = new HostString("media.local");

        var expectedShare = new ShareLinkDto { Code = "AbCd123456", PublicUrl = "https://media.local/SchildiMessage/s/AbCd123456" };
        service
            .Setup(s => s.CreateShareLinkAsync(alice, It.IsAny<CreateShareLinkRequestDto>(), "https://media.local", It.IsAny<CancellationToken>()))
            .ReturnsAsync(MessageOperationResult<ShareLinkDto>.Ok(expectedShare));

        var created = await controller.CreateShareLink(new CreateShareLinkRequestDto { ItemId = Guid.NewGuid() });
        var obj = Assert.IsType<ObjectResult>(created.Result);
        Assert.Equal(StatusCodes.Status201Created, obj.StatusCode);
        Assert.Equal("AbCd123456", Assert.IsType<ShareLinkDto>(obj.Value).Code);
    }

    [Fact]
    public async Task SessionNotificationDispatcher_SendsNativeDisplayMessageAndRedactsSpoilers()
    {
        var sessionManager = new Mock<ISessionManager>();
        var recipientId = Guid.NewGuid();
        var senderId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var messageId = Guid.NewGuid();

        var activeSession = new SessionInfo(sessionManager.Object, NullLogger<SessionInfo>.Instance)
        {
            Id = "sess-1",
            UserId = recipientId,
            LastActivityDate = DateTime.UtcNow
        };
        var inactiveOtherSession = new SessionInfo(sessionManager.Object, NullLogger<SessionInfo>.Instance)
        {
            Id = "sess-other",
            UserId = Guid.NewGuid(),
            LastActivityDate = DateTime.UtcNow
        };

        sessionManager.SetupGet(m => m.Sessions).Returns([activeSession, inactiveOtherSession]);

        GeneralCommand? captured = null;
        sessionManager
            .Setup(m => m.SendGeneralCommand(string.Empty, "sess-1", It.IsAny<GeneralCommand>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, GeneralCommand, CancellationToken>((_, _, cmd, _) => captured = cmd)
            .Returns(Task.CompletedTask);

        var dispatcher = new SessionNotificationDispatcher(sessionManager.Object, NullLogger<SessionNotificationDispatcher>.Instance);
        await dispatcher.NotifyRecommendationAsync(new DirectMessageDto
        {
            Id = messageId,
            ItemId = itemId,
            Item = new SharedItemSummaryDto { ItemId = itemId, Name = "The Sixth Sense" },
            Sender = new MessageUserDto { UserId = senderId, UserName = "Lisa", PrimaryImageTag = "img1" },
            Recipient = new MessageUserDto { UserId = recipientId, UserName = "Max" },
            Text = "Er war die ganze Zeit tot!",
            IsSpoiler = true
        }, CancellationToken.None);

        Assert.NotNull(captured);
        Assert.Equal(GeneralCommandType.DisplayMessage, captured!.Name);
        Assert.Equal("Empfehlung von Lisa", captured.Arguments["Header"]);
        Assert.DoesNotContain("tot", captured.Arguments["Text"]);
        Assert.Contains("Spoiler", captured.Arguments["Text"]);
        Assert.Equal(messageId.ToString("N"), captured.Arguments["SchildiMessageId"]);
        Assert.Equal(itemId.ToString("N"), captured.Arguments["SchildiItemId"]);
        Assert.Equal("Lisa", captured.Arguments["SchildiSenderName"]);
    }

    [Fact]
    public async Task MaintenanceTask_PrunesExpiredSharesAndOldMessages()
    {
        using var path = new TempDataPathProvider();
        var now = new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero);
        var messageStore = new JsonMessageStore(path, NullLogger<JsonMessageStore>.Instance);
        var shareStore = new JsonShareLinkStore(path, NullLogger<JsonShareLinkStore>.Instance);
        var config = new StaticConfigProvider(new PluginConfiguration { MessageRetentionDays = 30 });
        var timeProvider = new FakeTimeProvider(now);

        var sender = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        await messageStore.AddRangeAsync(
        [
            new DirectMessageRecord { Id = Guid.NewGuid(), ItemId = Guid.NewGuid(), SenderUserId = sender, RecipientUserId = recipient, CreatedAtUtc = now.AddDays(-45) },
            new DirectMessageRecord { Id = Guid.NewGuid(), ItemId = Guid.NewGuid(), SenderUserId = sender, RecipientUserId = recipient, CreatedAtUtc = now.AddDays(-5) }
        ], CancellationToken.None);

        await shareStore.TryAddAsync(new ShareLinkRecord { Code = "OLD1234567", ItemId = Guid.NewGuid(), CreatorUserId = sender, CreatedAtUtc = now.AddDays(-10), ExpiresAtUtc = now.AddDays(-1) }, CancellationToken.None);
        await shareStore.TryAddAsync(new ShareLinkRecord { Code = "NEW1234567", ItemId = Guid.NewGuid(), CreatorUserId = sender, CreatedAtUtc = now.AddDays(-1), ExpiresAtUtc = now.AddDays(10) }, CancellationToken.None);

        var task = new MessageMaintenanceTask(
            messageStore,
            shareStore,
            config,
            NullLogger<MessageMaintenanceTask>.Instance,
            timeProvider);

        await task.ExecuteAsync(new Progress<double>(), CancellationToken.None);

        Assert.Single(await messageStore.GetInboxAsync(recipient, CancellationToken.None));
        Assert.Null(await shareStore.GetByCodeAsync("OLD1234567", CancellationToken.None));
        Assert.NotNull(await shareStore.GetByCodeAsync("NEW1234567", CancellationToken.None));
    }
}
