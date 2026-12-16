using Jellyfin.Plugin.SchildiConnect.Configuration;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiConnect.Tests;

public sealed class VoteAndDeskTests
{
    [Fact]
    public async Task VoteSession_TalliesWinnerAndMatchFinderFindsOverlap()
    {
        using var path = new TempDataPathProvider();
        using var store = new JsonVoteStore(path);
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 19, 0, 0, TimeSpan.Zero));
        var cfg = new StaticConfigProvider(new PluginConfiguration());
        var dispatcher = new RecordingNotificationDispatcher();

        var alice = TestFactories.CreateUser("Alice");
        var bob = TestFactories.CreateUser("Bob");
        var m1 = TestFactories.CreateMovie("Dune: Part Two", 2024);
        var m2 = TestFactories.CreateMovie("Arrival", 2016);

        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUserById(alice.Id)).Returns(alice);
        users.Setup(u => u.GetUserById(bob.Id)).Returns(bob);

        var library = new Mock<ILibraryManager>();
        foreach (var u in new[] { alice, bob })
        {
            library.Setup(l => l.GetItemById<BaseItem>(m1.Id, u)).Returns(m1);
            library.Setup(l => l.GetItemById<BaseItem>(m2.Id, u)).Returns(m2);
        }

        var host = new Mock<IServerApplicationHost>();
        host.Setup(h => h.SystemId).Returns("srv-1");
        host.Setup(h => h.FriendlyName).Returns("Kino");

        var svc = new VoteService(users.Object, library.Object, new Mock<IUserDataManager>().Object, host.Object, store, cfg, dispatcher, time);

        var created = await svc.CreateSessionAsync(alice, new CreateVoteSessionRequest
        {
            Title = "Samstagabend",
            ParticipantUserIds = [bob.Id],
            CandidateItemIds = [m1.Id, m2.Id]
        }, CancellationToken.None);

        Assert.Equal(ConnectOperationStatus.Ok, created.Status);
        var code = created.Value!.Code;
        Assert.False(created.Value.ResultsVisible);

        await svc.CastVoteAsync(alice, code, new CastVoteRequest { ItemId = m1.Id, Choice = "Maybe" }, CancellationToken.None);
        await svc.CastVoteAsync(alice, code, new CastVoteRequest { ItemId = m2.Id, Choice = "Yes" }, CancellationToken.None);
        await svc.CastVoteAsync(bob, code, new CastVoteRequest { ItemId = m1.Id, Choice = "No" }, CancellationToken.None);
        await svc.CastVoteAsync(bob, code, new CastVoteRequest { ItemId = m2.Id, Choice = "Yes" }, CancellationToken.None);

        var closed = await svc.CloseSessionAsync(alice, code, CancellationToken.None);
        Assert.Equal(ConnectOperationStatus.Ok, closed.Status);
        Assert.Equal(m2.Id, closed.Value!.WinnerItemId);
        Assert.True(closed.Value.ResultsVisible);

        // Async match finder
        await svc.RecordSwipeAsync(alice, new SwipeRequest { ItemId = m1.Id, WantToWatch = true }, CancellationToken.None);
        await svc.RecordSwipeAsync(bob, new SwipeRequest { ItemId = m1.Id, WantToWatch = true }, CancellationToken.None);
        await svc.RecordSwipeAsync(alice, new SwipeRequest { ItemId = m2.Id, WantToWatch = true }, CancellationToken.None);

        var matches = await svc.GetMatchesAsync(alice, [bob.Id], CancellationToken.None);
        Assert.Equal(ConnectOperationStatus.Ok, matches.Status);
        Assert.Single(matches.Value!);
        Assert.Equal(m1.Id, matches.Value![0].ItemId);
    }

    [Fact]
    public async Task DeskService_IssueTriageAutoFulfillRequestAndAnnouncements()
    {
        using var path = new TempDataPathProvider();
        using var store = new JsonDeskStore(path);
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 19, 0, 0, TimeSpan.Zero));
        var cfg = new StaticConfigProvider(new PluginConfiguration());
        var dispatcher = new RecordingNotificationDispatcher();

        var admin = TestFactories.CreateUser("Alex", isAdmin: true);
        var lisa = TestFactories.CreateUser("Lisa");
        var movie = TestFactories.CreateMovie("Interstellar", 2014, tmdbId: "157336");

        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUsers()).Returns([admin, lisa]);
        users.Setup(u => u.GetUserById(admin.Id)).Returns(admin);
        users.Setup(u => u.GetUserById(lisa.Id)).Returns(lisa);

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById<BaseItem>(movie.Id, lisa)).Returns(movie);
        library.Setup(l => l.GetItemById<BaseItem>(movie.Id, admin)).Returns(movie);

        var svc = new DeskService(users.Object, library.Object, store, cfg, dispatcher, time);

        // Report issue
        var issue = await svc.CreateIssueAsync(lisa, new CreateIssueReportRequest
        {
            ItemId = movie.Id,
            Category = "Audio",
            Description = "Ton ab 30:00 asynchron",
            PositionTicks = TimeSpan.FromMinutes(30).Ticks,
            PlayMethod = "DirectPlay"
        }, CancellationToken.None);

        Assert.Equal(ConnectOperationStatus.Ok, issue.Status);
        Assert.Null(issue.Value!.ServerFileName); // Non-admin doesn't see server path

        var adminIssues = await svc.GetIssuesAsync(admin, CancellationToken.None);
        Assert.Equal("Interstellar.mkv", adminIssues.Value![0].ServerFileName);

        var resolved = await svc.UpdateIssueAsync(admin, issue.Value.Id, new UpdateIssueReportRequest
        {
            Status = "Resolved",
            AdminNote = "Neu gemuxt!"
        }, CancellationToken.None);
        Assert.Equal("Resolved", resolved.Value!.Status);

        // Media request auto-fulfilled on ItemAdded via TmdbId
        var req = await svc.CreateMediaRequestAsync(lisa, new CreateMediaRequestRequest
        {
            Title = "Interstellar",
            MediaType = "Movie",
            TmdbId = "157336"
        }, CancellationToken.None);
        Assert.Equal("Pending", req.Value!.Status);

        await svc.OnItemAddedAsync(movie, CancellationToken.None);

        var listReqs = await svc.GetMediaRequestsAsync(lisa, CancellationToken.None);
        Assert.Equal("Available", listReqs.Value![0].Status);
        Assert.Equal(movie.Id, listReqs.Value[0].FulfilledItemId);

        // Withdraw: only the requester (or an admin) may remove a request
        var wish = await svc.CreateMediaRequestAsync(admin, new CreateMediaRequestRequest { Title = "Dune", MediaType = "Movie" }, CancellationToken.None);
        Assert.Equal(ConnectOperationStatus.NotFound, (await svc.DeleteMediaRequestAsync(lisa, wish.Value!.Id, CancellationToken.None)).Status);
        Assert.Equal(ConnectOperationStatus.Ok, (await svc.DeleteMediaRequestAsync(lisa, req.Value.Id, CancellationToken.None)).Status);
        Assert.Empty((await svc.GetMediaRequestsAsync(lisa, CancellationToken.None)).Value!);
        Assert.Equal(ConnectOperationStatus.Ok, (await svc.DeleteMediaRequestAsync(admin, wish.Value.Id, CancellationToken.None)).Status);

        // Admin announcement + dismiss
        var ann = await svc.CreateAnnouncementAsync(admin, new CreateAnnouncementRequest
        {
            Title = "Wartung",
            Body = "Sonntag 23 Uhr Neustart",
            Severity = "Maintenance"
        }, CancellationToken.None);
        Assert.Equal(ConnectOperationStatus.Ok, ann.Status);

        await svc.DismissAnnouncementAsync(lisa, ann.Value!.Id, CancellationToken.None);
        var visible = await svc.GetAnnouncementsAsync(lisa, includeDismissed: false, CancellationToken.None);
        Assert.Empty(visible.Value!);
    }
}
