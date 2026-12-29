using Jellyfin.Data;
using Jellyfin.Data.Events.Users;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiConnect.Configuration;
using Jellyfin.Plugin.SchildiConnect.Controllers;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiConnect.Tests;

public sealed class ReleaseTests : IDisposable
{
    private readonly TempDataPathProvider _path = new();
    private readonly PluginConfiguration _config = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 24, 18, 0, 0, TimeSpan.Zero));
    private readonly Mock<ILibraryManager> _library = new();
    private readonly Mock<IUserManager> _users = new();
    private readonly Mock<IDeskService> _desk = new();
    private readonly Mock<IRadarService> _radar = new();
    private readonly Mock<IMessageService> _messages = new();
    private readonly User _admin = TestFactories.CreateUser("Admin", isAdmin: true);
    private readonly User _guest = TestFactories.CreateUser("Gast");
    private readonly List<BaseItem> _items = [];
    private readonly ReleaseStore _store;
    private readonly JsonRadarStore _radarStore;
    private readonly JsonDeskStore _deskStore;
    private readonly ReleaseService _service;

    public ReleaseTests()
    {
        _users.Setup(u => u.GetUsers()).Returns(() => [_admin, _guest]);
        _library.Setup(l => l.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => _items.Find(i => i.Id == id)!);
        _library.Setup(l => l.GetItemById<BaseItem>(It.IsAny<Guid>(), It.IsAny<User>())).Returns((Guid id, User _) => _items.Find(i => i.Id == id));
        _library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns((InternalItemsQuery q) => _items
            .Where(i => q.Tags.Length == 0 || i.Tags.Intersect(q.Tags).Any())
            .Where(i => q.AncestorIds.Length == 0 || (i is Episode e && (q.AncestorIds.Contains(e.SeriesId) || q.AncestorIds.Contains(e.SeasonId))))
            .ToList());
        _messages.Setup(m => m.GetPluginInfo(null)).Returns(new ConnectPluginInfoDto { ServerId = "srv-1", ServerName = "Kino" });
        BaseItem.LibraryManager = _library.Object;

        _store = new ReleaseStore(_path);
        _radarStore = new JsonRadarStore(_path);
        _deskStore = new JsonDeskStore(_path);
        _service = new ReleaseService(_library.Object, _users.Object, _store, _deskStore, _radarStore, _desk.Object, _radar.Object, new StaticConfigProvider(_config), _time);
    }

    public void Dispose()
    {
        _service.Dispose();
        _store.Dispose();
        _radarStore.Dispose();
        _deskStore.Dispose();
        _path.Dispose();
    }

    [Fact]
    public async Task OnlyTheButtonUnlocks_NeverTheLinkItself()
    {
        var movie = Add(TestFactories.CreateMovie("Dune"));
        var code = (await _service.LockAsync(_admin, [movie.Id], default)).Value!.Code;
        var page = new BridgeController(_messages.Object, null!, _service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        // A messenger building a preview opens the link as often as it likes.
        for (var i = 0; i < 3; i++)
        {
            var preview = await page.OpenUnlock(code);
            Assert.Contains("<form method=\"post\">", preview.Content);
            Assert.Contains($"href=\"schildi://unlock/{code}", preview.Content);
            Assert.DoesNotContain("Dune", preview.Content);
            Assert.DoesNotContain("{{", preview.Content);
        }

        Assert.True(IsLocked(movie));

        Assert.Contains("Vorhang auf!", (await page.Unlock(code)).Content);
        Assert.False(IsLocked(movie));
        Assert.Equal(_time.GetUtcNow().UtcDateTime, movie.DateCreated);

        Assert.Contains("Schon freigeschaltet", (await page.Unlock(code)).Content);
        Assert.Contains("Schon freigeschaltet", (await page.OpenUnlock(code)).Content);
        _radar.Verify(r => r.OnItemAddedAsync(movie, It.IsAny<CancellationToken>()), Times.Once);

        Assert.Equal(StatusCodes.Status404NotFound, (await page.OpenUnlock("falsch")).StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, (await page.Unlock("falsch")).StatusCode);
    }

    [Fact]
    public async Task OnlyAdminsLockAndList()
    {
        var movie = Add(TestFactories.CreateMovie("Dune"));

        Assert.Equal(ConnectOperationStatus.Forbidden, (await _service.LockAsync(_guest, [movie.Id], default)).Status);
        Assert.Equal(ConnectOperationStatus.Forbidden, (await _service.GetLockedAsync(_guest, default)).Status);
        Assert.False(IsLocked(movie));

        var first = await _service.LockAsync(_admin, [movie.Id], default);
        var second = await _service.LockAsync(_admin, [movie.Id], default);
        Assert.Equal(first.Value!.Code, second.Value!.Code);
        Assert.Equal(movie.Id, Assert.Single((await _service.GetLockedAsync(_admin, default)).Value!).ItemId);
    }

    [Fact]
    public async Task LockingAgain_InvalidatesTheUsedCode()
    {
        var movie = Add(TestFactories.CreateMovie("Dune"));
        var used = (await _service.LockAsync(_admin, [movie.Id], default)).Value!.Code;
        await _service.UnlockAsync(used, _guest, default);

        var fresh = (await _service.LockAsync(_admin, [movie.Id], default)).Value!.Code;

        Assert.NotEqual(used, fresh);
        Assert.Equal(ConnectOperationStatus.NotFound, (await _service.UnlockAsync(used, _guest, default)).Status);
        Assert.True(IsLocked(movie));
    }

    [Fact]
    public async Task EverybodyButAdminsIsBlocked_AndOwnBlockedTagsSurvive()
    {
        _guest.SetPreference(PreferenceKind.BlockedTags, ["Horror"]);
        await _service.SyncUsersAsync();
        await _service.SyncUsersAsync();

        Assert.Equal(["Horror", ReleaseService.LockTag], _guest.GetPreference(PreferenceKind.BlockedTags));
        Assert.Empty(_admin.GetPreference(PreferenceKind.BlockedTags));
        _users.Verify(u => u.UpdateUserAsync(_guest), Times.Once);

        _guest.SetPermission(PermissionKind.IsAdministrator, true);
        await _service.SyncUserAsync(_guest);
        Assert.Equal(["Horror"], _guest.GetPreference(PreferenceKind.BlockedTags));
    }

    [Fact]
    public async Task ReplacedFile_StaysLockedUnderTheSameCode()
    {
        var old = Add(MovieFile("Dune.720p.mkv"));
        var code = (await _service.LockAsync(_admin, [old.Id], default)).Value!.Code;
        _items.Remove(old);
        _service.OnItemRemoved(old);

        // The switch is off, still the better file must not slip through.
        var better = Add(MovieFile("Dune.2160p.mkv"));
        Assert.True(await _service.HoldBackNewItemAsync(better, default));
        Assert.True(IsLocked(better));

        Assert.Equal(better.Id, (await _service.UnlockAsync(code, _guest, default)).Value!.ItemId);
        Assert.False(IsLocked(better));
    }

    [Fact]
    public async Task Switch_LocksOnlyTheTopmostNewTitle()
    {
        _config.LockNewItems = true;

        var series = Add(new Series { Id = Guid.NewGuid(), Name = "Dark", Path = "/tv/Dark" });
        var season = Add(new Season { Id = Guid.NewGuid(), SeriesId = series.Id, IndexNumber = 1, Path = "/tv/Dark/Season 1" });
        var episode = Add(EpisodeFile(series, season, 1, "a.mkv"));
        Assert.True(await _service.HoldBackNewItemAsync(series, default));
        Assert.True(await _service.HoldBackNewItemAsync(season, default));
        Assert.True(await _service.HoldBackNewItemAsync(episode, default));
        Assert.True(IsLocked(series));
        Assert.False(IsLocked(season) || IsLocked(episode));

        var code = Assert.Single((await _service.GetLockedAsync(_admin, default)).Value!).Code;
        await _service.UnlockAsync(code, _guest, default);
        _radar.Verify(r => r.OnItemAddedAsync(episode, It.IsAny<CancellationToken>()), Times.Once);

        // Next week's episode gets its own code.
        // The scan announces it with nothing but its folder; series and number are filled in later.
        var next = Add(new Episode { Id = Guid.NewGuid(), ParentId = season.Id, Path = $"{season.Path}/b.mkv" });
        season.ParentId = series.Id;
        _library.Setup(l => l.FillMissingEpisodeNumbersFromPath(next, false)).Callback(() => (next.ParentIndexNumber, next.IndexNumber) = (1, 2)).Returns(true);
        Assert.True(await _service.HoldBackNewItemAsync(next, default));
        Assert.True(IsLocked(next));

        _config.LockNewItems = false;
        _items.Remove(next);
        var replaced = Add(EpisodeFile(series, season, 2, "b.2160p.mkv"));
        Assert.True(await _service.HoldBackNewItemAsync(replaced, default));
        _config.LockNewItems = true;

        // A better file for the visible first episode is not a new title.
        _items.Remove(episode);
        _service.OnItemRemoved(episode);
        var better = Add(EpisodeFile(series, season, 1, "a.2160p.mkv"));
        Assert.False(await _service.HoldBackNewItemAsync(better, default));
        Assert.False(IsLocked(better));
    }

    [Fact]
    public async Task MetadataRefresh_KeepsTheLockUntilUnlocked()
    {
        var movie = Add(TestFactories.CreateMovie("Dune"));
        var other = Add(TestFactories.CreateMovie("Arrival"));
        var code = (await _service.LockAsync(_admin, [movie.Id], default)).Value!.Code;

        movie.Tags = ["Wüste"]; // "Identify" replaced all tags
        Assert.NotEqual(ItemUpdateType.None, await _service.EnforceAsync(movie, default));
        Assert.Equal(["Wüste", ReleaseService.LockTag], movie.Tags);
        Assert.Equal(ItemUpdateType.None, await _service.EnforceAsync(other, default));

        await _service.UnlockAsync(code, _guest, default);
        movie.Tags = ["Wüste", ReleaseService.LockTag]; // read back from an old NFO
        await _service.EnforceAsync(movie, default);
        Assert.Equal(["Wüste"], movie.Tags);
    }

    [Fact]
    public async Task NobodyHearsAboutALockedTitle()
    {
        _config.LockNewItems = true;
        using var stop = new CancellationTokenSource();
        var hooks = new LibraryActivityHostedService(_library.Object, _desk.Object, _radar.Object, _service, NullLogger<LibraryActivityHostedService>.Instance) { SettleTime = TimeSpan.Zero };
        await hooks.StartAsync(stop.Token);

        var movie = Add(TestFactories.CreateMovie("Dune"));
        ScanAdds(movie);

        Assert.True(IsLocked(movie));
        _desk.Verify(d => d.OnItemAddedAsync(It.IsAny<BaseItem>(), It.IsAny<CancellationToken>()), Times.Never);
        _radar.Verify(r => r.OnItemAddedAsync(It.IsAny<BaseItem>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OneCode_UnlocksSeveralEpisodes()
    {
        var series = Add(new Series { Id = Guid.NewGuid(), Name = "Dark", Path = "/tv/Dark" });
        var season = Add(new Season { Id = Guid.NewGuid(), SeriesId = series.Id, IndexNumber = 1, Path = "/tv/Dark/Season 1" });
        var episodes = Enumerable.Range(1, 4).Select(n => Add(EpisodeFile(series, season, n, $"{n}.mkv"))).ToList();
        var ownCode = (await _service.LockAsync(_admin, [episodes[1].Id], default)).Value!.Code;

        // Picked in any order, one of them already locked on its own.
        Guid[] picked = [episodes[2].Id, episodes[1].Id, episodes[0].Id];
        var shared = (await _service.LockAsync(_admin, picked, default)).Value!;
        Assert.Equal([episodes[0].Id, episodes[1].Id, episodes[2].Id], shared.Items.Select(i => i.ItemId));
        Assert.Equal(episodes[0].Id, shared.ItemId);
        Assert.Null(await _service.CountLockedAsync(ownCode, default));
        Assert.Equal(3, await _service.CountLockedAsync(shared.Code, default));
        Assert.Equal(shared.Code, (await _service.LockAsync(_admin, picked, default)).Value!.Code);
        Assert.Equal(shared.Code, (await _service.LockAsync(_admin, [episodes[1].Id], default)).Value!.Code);
        Assert.Equal(3, Assert.Single((await _service.GetLockedAsync(_admin, default)).Value!).Items.Count);

        // One unknown title: nothing is locked.
        Assert.Equal(ConnectOperationStatus.NotFound, (await _service.LockAsync(_admin, [episodes[3].Id, Guid.NewGuid()], default)).Status);
        Assert.False(IsLocked(episodes[3]));

        var result = (await _service.UnlockAsync(shared.Code, _guest, default)).Value!;
        Assert.Equal((episodes[0].Id, 3, false, false), (result.ItemId, result.TitleCount, result.AlreadyUnlocked, result.StillHidden));
        Assert.Equal(["Folge 1", "Folge 2", "Folge 3"], result.Items.Select(i => i.Name));
        Assert.DoesNotContain(episodes, IsLocked);
        _radar.Verify(r => r.OnItemAddedAsync(It.IsAny<Episode>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        Assert.True((await _service.UnlockAsync(shared.Code, _guest, default)).Value!.AlreadyUnlocked);

        // Locked again, the used code must not work a second time.
        await _service.LockAsync(_admin, [episodes[0].Id], default);
        await _service.UnlockAsync(shared.Code, _guest, default);
        Assert.True(IsLocked(episodes[0]));
    }

    [Fact]
    public async Task ASeasonAndItsEpisodeUnderOneCode_AreAnnouncedOnce()
    {
        var series = Add(new Series { Id = Guid.NewGuid(), Name = "Dark", Path = "/tv/Dark" });
        var season = Add(new Season { Id = Guid.NewGuid(), SeriesId = series.Id, IndexNumber = 1, Path = "/tv/Dark/Season 1" });
        var episode = Add(EpisodeFile(series, season, 1, "1.mkv"));

        var code = (await _service.LockAsync(_admin, [episode.Id, season.Id], default)).Value!.Code;
        var result = (await _service.UnlockAsync(code, _guest, default)).Value!;

        Assert.False(result.StillHidden);
        Assert.False(IsLocked(season) || IsLocked(episode));
        _radar.Verify(r => r.OnItemAddedAsync(episode, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Radar_IgnoresABetterFile()
    {
        using var stop = new CancellationTokenSource();
        var hooks = new LibraryActivityHostedService(_library.Object, _desk.Object, _radar.Object, _service, NullLogger<LibraryActivityHostedService>.Instance) { SettleTime = TimeSpan.Zero };
        await hooks.StartAsync(stop.Token);
        var series = Add(new Series { Id = Guid.NewGuid(), Name = "Dark", Path = "/tv/Dark" });
        var season = Add(new Season { Id = Guid.NewGuid(), SeriesId = series.Id, IndexNumber = 1, Path = "/tv/Dark/Season 1" });
        var old = Add(EpisodeFile(series, season, 1, "a.mkv"));
        var better = Add(EpisodeFile(series, season, 1, "a.2160p.mkv"));

        ScanAdds(old);
        _library.Raise(l => l.ItemRemoved += null, this, new ItemChangeEventArgs { Item = old });
        ScanAdds(better);

        _radar.Verify(r => r.OnItemAddedAsync(old, It.IsAny<CancellationToken>()), Times.Once);
        _radar.Verify(r => r.OnItemAddedAsync(better, It.IsAny<CancellationToken>()), Times.Never);
        _desk.Verify(d => d.OnItemAddedAsync(better, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Locking_TakesBackWhatWasAlreadyAnnounced()
    {
        var movie = Add(TestFactories.CreateMovie("Dune"));
        await _radarStore.UpsertBundledEventAsync(_guest.Id, "item:1", movie.Id, movie.Id, "Neu verfügbar: Dune", "Genre", _time.GetUtcNow(), default);
        await _deskStore.AddRequestAsync(new MediaRequestRecord { Id = Guid.NewGuid(), RequesterUserId = _guest.Id, Title = "Dune", Status = "Available", FulfilledItemId = movie.Id }, default);

        await _service.LockAsync(_admin, [movie.Id], default);

        Assert.Empty(await _radarStore.GetFeedAsync(_guest.Id, default));
        Assert.Equal("Approved", Assert.Single(await _deskStore.GetRequestsAsync(_guest.Id, default)).Status);
    }

    [Theory]
    [InlineData("Series", "Dark", "Abonniert: Dark")]
    [InlineData("Genre", "Mystery", "Genre: Mystery")]
    [InlineData("Person", "Louis Hofmann", "Folgt: Louis Hofmann")]
    [InlineData("Person", "Emily Watson", null)]
    [InlineData("watched", "", "Deine Serie")]
    [InlineData("nothing", "", null)]
    public async Task Radar_AnnouncesOnlyWhatSomebodyFollows(string kind, string name, string? reason)
    {
        var series = Add(new Series { Id = Guid.NewGuid(), Name = "Dark" });
        var episode = Add(TestFactories.CreateEpisode("Dark", series.Id, 1, 3, "dark.s01e03.1080p"));
        episode.Path = "/tv/Dark/Season 1/dark.s01e03.1080p.mkv"; // no metadata found: the title is still the file name
        episode.Genres = ["Mystery"];
        if (reason is null ? name.Length > 0 : kind != "watched")
        {
            await _radarStore.UpsertSubscriptionAsync(new RadarSubscriptionRecord { Id = Guid.NewGuid(), UserId = _guest.Id, Kind = kind, TargetId = kind == "Series" ? series.Id : Guid.NewGuid(), TargetName = name }, default);
        }

        _library.Setup(l => l.GetPeople(episode)).Returns([new PersonInfo { Name = "Louis Hofmann" }]);
        _library.Setup(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.IsFavorite == true))).Returns([]);
        _library.Setup(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.IsPlayed == true && q.User == _guest && q.AncestorIds.Contains(series.Id)))).Returns(kind == "watched" ? [episode] : []);
        _library.Setup(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.IsPlayed == true && q.User == _admin))).Returns([]);
        _messages.Setup(m => m.GetPreferencesAsync(It.IsAny<User>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ConnectPreferencesDto { AutoTrackWatchedSeries = true });
        var radar = new RadarService(_users.Object, _library.Object, _radarStore, _messages.Object, new StaticConfigProvider(_config), new RecordingNotificationDispatcher(), _time);

        await radar.OnItemAddedAsync(episode, default);

        var feed = await _radarStore.GetFeedAsync(_guest.Id, default);
        Assert.Equal(reason is null ? [] : [(series.Id, "Dark · S1E3", reason)], feed.Select(e => (e.ItemId, e.Headline, e.Reason)));
        Assert.Empty(await _radarStore.GetFeedAsync(_admin.Id, default));
    }

    [Fact]
    public async Task NewTitles_AreAnnouncedOnceTheirMetadataIsThere()
    {
        using var stop = new CancellationTokenSource();
        var hooks = new LibraryActivityHostedService(_library.Object, _desk.Object, _radar.Object, _service, NullLogger<LibraryActivityHostedService>.Instance) { SettleTime = TimeSpan.Zero };
        await hooks.StartAsync(stop.Token);
        var movie = Add(TestFactories.CreateMovie("Dune"));
        void VerifyAnnounced(Times times)
        {
            _desk.Verify(d => d.OnItemAddedAsync(movie, It.IsAny<CancellationToken>()), times);
            _radar.Verify(r => r.OnItemAddedAsync(movie, It.IsAny<CancellationToken>()), times);
        }

        _library.Raise(l => l.ItemAdded += null, this, new ItemChangeEventArgs { Item = movie });
        _library.Raise(l => l.ItemUpdated += null, this, new ItemChangeEventArgs { Item = movie });
        VerifyAnnounced(Times.Never());

        movie.DateLastRefreshed = _time.GetUtcNow().UtcDateTime;
        _library.Raise(l => l.ItemUpdated += null, this, new ItemChangeEventArgs { Item = movie });
        _library.Raise(l => l.ItemUpdated += null, this, new ItemChangeEventArgs { Item = movie });
        VerifyAnnounced(Times.Once());
    }

    private void ScanAdds(BaseItem item)
    {
        _library.Raise(l => l.ItemAdded += null, this, new ItemChangeEventArgs { Item = item });
        item.DateLastRefreshed = _time.GetUtcNow().UtcDateTime;
        _library.Raise(l => l.ItemUpdated += null, this, new ItemChangeEventArgs { Item = item });
    }

    private static bool IsLocked(BaseItem item) => item.Tags.Contains(ReleaseService.LockTag);

    private static Movie MovieFile(string file) => new() { Id = Guid.NewGuid(), Name = "Dune", Path = $"/movies/Dune (2021)/{file}" };

    private static Episode EpisodeFile(Series series, Season season, int number, string file)
    {
        var episode = TestFactories.CreateEpisode(series.Name, series.Id, 1, number, $"Folge {number}");
        episode.SeasonId = season.Id;
        episode.Path = $"{season.Path}/{file}";
        return episode;
    }

    [Fact]
    public async Task EditedAccessRules_GetTheLockBack()
    {
        _users.Setup(u => u.GetUserById(_guest.Id)).Returns(_guest);
        var consumer = new ReleaseUserConsumer(_service, _users.Object);

        await consumer.OnEvent(new UserCreatedEventArgs(_guest));
        Assert.Contains(ReleaseService.LockTag, _guest.GetPreference(PreferenceKind.BlockedTags));

        _guest.SetPreference(PreferenceKind.BlockedTags, ["Horror"]);
        await consumer.OnEvent(new UserUpdatedEventArgs(_guest));
        Assert.Equal(["Horror", ReleaseService.LockTag], _guest.GetPreference(PreferenceKind.BlockedTags));
    }

    [Fact]
    public async Task SelectedUsers_MayDoItWithoutBeingAdmin()
    {
        var movie = Add(TestFactories.CreateMovie("Dune"));
        await _service.LockAsync(_admin, [movie.Id], default);
        Assert.Equal(ConnectOperationStatus.Forbidden, (await _service.LockAsync(_guest, [movie.Id], default)).Status);
        Assert.Equal(ConnectOperationStatus.Forbidden, _service.SetLockNewItems(_guest, true).Status);
        Assert.False(_config.LockNewItems);

        _config.ReleaseManagerUserIds = [_guest.Id];
        await _service.SyncUsersAsync();
        Assert.DoesNotContain(ReleaseService.LockTag, _guest.GetPreference(PreferenceKind.BlockedTags));
        Assert.Single((await _service.GetLockedAsync(_guest, default)).Value!);
        Assert.Equal(ConnectOperationStatus.Ok, (await _service.LockAsync(_guest, [movie.Id], default)).Status);
        Assert.Equal(ConnectOperationStatus.Ok, _service.SetLockNewItems(_guest, true).Status);
        Assert.True(_config.LockNewItems);

        // A library the user cannot open stays closed.
        _library.Setup(l => l.GetItemById<BaseItem>(movie.Id, _guest)).Returns((BaseItem?)null);
        Assert.Empty((await _service.GetLockedAsync(_guest, default)).Value!);
        Assert.Equal(ConnectOperationStatus.NotFound, (await _service.LockAsync(_guest, [movie.Id], default)).Status);

        _config.ReleaseManagerUserIds = [];
        await _service.SyncUsersAsync();
        Assert.Contains(ReleaseService.LockTag, _guest.GetPreference(PreferenceKind.BlockedTags));
    }

    private T Add<T>(T item)
        where T : BaseItem
    {
        _items.Add(item);
        return item;
    }
}
