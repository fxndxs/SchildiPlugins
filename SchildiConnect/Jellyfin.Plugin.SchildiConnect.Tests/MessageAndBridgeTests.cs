using Jellyfin.Plugin.SchildiConnect.Configuration;
using Jellyfin.Plugin.SchildiConnect.Controllers;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiConnect.Tests;

public sealed class MessageAndBridgeTests
{
    [Fact]
    public async Task SendReactAndShareBridge_WorkEndToEndWithoutLeakingMetadata()
    {
        using var path = new TempDataPathProvider();
        using var store = new JsonMessageStore(path);
        using var voteStore = new JsonVoteStore(path);
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 18, 0, 0, TimeSpan.Zero));
        var cfg = new StaticConfigProvider(new PluginConfiguration { PublicBaseUrl = "https://kino.example.com" });
        var dispatcher = new RecordingNotificationDispatcher();

        var alice = TestFactories.CreateUser("Alice");
        var bob = TestFactories.CreateUser("Bob");
        var movie = TestFactories.CreateMovie("Interstellar", 2014, 169);

        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUsers()).Returns([alice, bob]);
        users.Setup(u => u.GetUserById(alice.Id)).Returns(alice);
        users.Setup(u => u.GetUserById(bob.Id)).Returns(bob);

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById<BaseItem>(movie.Id, alice)).Returns(movie);
        library.Setup(l => l.GetItemById<BaseItem>(movie.Id, bob)).Returns(movie);

        var host = new Mock<IServerApplicationHost>();
        host.Setup(h => h.SystemId).Returns("srv-123");
        host.Setup(h => h.FriendlyName).Returns("Home Cinema");

        var msgService = new MessageService(users.Object, library.Object, host.Object, store, cfg, dispatcher, time);
        var userData = new Mock<IUserDataManager>();
        var voteService = new VoteService(users.Object, library.Object, userData.Object, host.Object, voteStore, cfg, dispatcher, time);

        // Send direct recommendation
        var sent = await msgService.SendMessagesAsync(alice, new SendMessageRequest
        {
            ItemId = movie.Id,
            RecipientUserIds = [bob.Id],
            Text = "Docking-Szene!",
            StartPositionTicks = TimeSpan.FromMinutes(42).Ticks
        }, CancellationToken.None);

        Assert.Equal(ConnectOperationStatus.Ok, sent.Status);
        Assert.Single(sent.Value!.Messages);
        Assert.Single(dispatcher.Recommendations);

        // Recipient reacts with "Watched" -> notifies original sender
        var msgId = sent.Value.Messages[0].Id;
        var reacted = await msgService.ReactToMessageAsync(bob, msgId, new ReactToMessageRequest
        {
            Kind = "Watched",
            Note = "Grandios!"
        }, CancellationToken.None);

        Assert.Equal(ConnectOperationStatus.Ok, reacted.Status);
        Assert.Equal("Watched", reacted.Value!.Reaction?.Kind);
        Assert.Equal("Grandios!", reacted.Value.Reaction?.Note);
        Assert.Single(dispatcher.GenericNotifications);
        Assert.Equal(alice.Id, dispatcher.GenericNotifications[0].Recipient);

        // Share link & anonymous HTML bridge
        var share = await msgService.CreateShareAsync(alice, new CreateShareLinkRequest
        {
            ItemId = movie.Id,
            Text = "Geheimer Tipp"
        }, CancellationToken.None);

        Assert.Equal(ConnectOperationStatus.Ok, share.Status);
        Assert.StartsWith("/SchildiConnect/s/", share.Value!.SharePath);

        var bridge = new BridgeController(msgService, voteService, null!)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var html = await bridge.OpenShare(share.Value.Code, CancellationToken.None);

        Assert.Equal(StatusCodes.Status200OK, html.StatusCode);
        Assert.Contains($"schildi://share/{share.Value.Code}?serverId=srv-123", html.Content);
        Assert.DoesNotContain("Interstellar", html.Content);
        Assert.DoesNotContain("Geheimer Tipp", html.Content);
    }

    [Theory]
    [InlineData(" https://seerr.example.com/ ", "https://seerr.example.com")]
    [InlineData("http://192.168.1.5:5055", "http://192.168.1.5:5055")]
    [InlineData("seerr.example.com", null)]
    [InlineData("", null)]
    public void SeerrUrl_IsNormalizedForTheApps(string configured, string? expected)
    {
        Assert.Equal(expected, new PluginConfiguration { SeerrUrl = configured }.GetNormalizedSeerrUrl());
    }
}
