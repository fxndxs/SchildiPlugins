using System.Text.Json;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiLibrary.Configuration;
using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Services;
using Jellyfin.Plugin.SchildiLibrary.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiLibrary.Tests;

internal sealed class StaticLibraryConfig(PluginConfiguration cfg) : ILibraryConfigurationProvider
{
    public PluginConfiguration Current => cfg;
    public string PluginVersion => "1.0.0";
}

internal sealed class TempLibraryPath : IPluginDataPathProvider, IDisposable
{
    public TempLibraryPath()
    {
        DataDirectoryPath = Path.Combine(Path.GetTempPath(), $"schildi-library-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(DataDirectoryPath);
    }

    public string DataDirectoryPath { get; }
    public void Dispose() { try { if (Directory.Exists(DataDirectoryPath)) Directory.Delete(DataDirectoryPath, true); } catch { } }
}

public sealed class LibraryAndSyncTests
{
    private static User MakeUser(string name)
    {
        var u = new User(name, "default", "default");
        u.Permissions.Add(new Permission(PermissionKind.IsAdministrator, false));
        return u;
    }

    [Fact]
    public async Task WatchlistTimelinesSmartListsAndBookSync_WorkEndToEnd()
    {
        using var path = new TempLibraryPath();
        using var wlStore = new JsonWatchlistStore(path);
        using var listStore = new JsonCustomListStore(path);
        using var syncStore = new JsonSyncStore(path);
        var cfg = new StaticLibraryConfig(new PluginConfiguration());

        var alice = MakeUser("Alice");
        var bob = MakeUser("Bob");
        var movie = new Movie { Id = Guid.NewGuid(), Name = "Captain America", ProductionYear = 2011, CommunityRating = 7.4f, RunTimeTicks = TimeSpan.FromMinutes(124).Ticks, Genres = ["Action"] };
        movie.ProviderIds["Tmdb"] = "1771";
        var book = new Book { Id = Guid.NewGuid(), Name = "Dune", ProductionYear = 1965 };

        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUserById(alice.Id)).Returns(alice);
        users.Setup(u => u.GetUserById(bob.Id)).Returns(bob);

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById<BaseItem>(movie.Id, It.IsAny<User>())).Returns(movie);
        library.Setup(l => l.GetItemById<BaseItem>(book.Id, It.IsAny<User>())).Returns(book);
        library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([movie]);

        var userData = new Mock<IUserDataManager>();
        userData.Setup(d => d.GetUserData(alice, movie)).Returns(new UserItemData { Key = "k", Played = false });
        userData.Setup(d => d.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), It.IsAny<User>()))
            .Returns(new Dictionary<Guid, UserItemData> { [movie.Id] = new() { Key = "k", Played = false } });

        var wlSvc = new WatchlistService(library.Object, userData.Object, wlStore, cfg);
        var smartEval = new SmartListEvaluator(library.Object, userData.Object);
        var listSvc = new CustomListService(users.Object, library.Object, userData.Object, listStore, smartEval, cfg);
        var syncSvc = new SyncService(library.Object, syncStore, cfg);

        // Watchlist add + auto-remove on played
        await wlSvc.AddAsync(alice, movie.Id, CancellationToken.None);
        Assert.Single((await wlSvc.GetWatchlistAsync(alice, CancellationToken.None)).Value!.Items);
        await wlSvc.OnUserDataSavedAsync(alice.Id, movie.Id, isPlayed: true, CancellationToken.None);
        Assert.Empty((await wlSvc.GetWatchlistAsync(alice, CancellationToken.None)).Value!.Items);

        // Collaborative Timeline with 1 available (by TmdbId) + 1 missing entry
        var created = await listSvc.CreateListAsync(alice, new SaveListRequest
        {
            Name = "MCU",
            Kind = "Timeline",
            Visibility = "Collaborative",
            Entries =
            [
                new ListEntryDto { Title = "Captain America", ReleaseYear = 2011, UniverseTime = "1943–1945", TmdbId = 1771 },
                new ListEntryDto { Title = "Captain Marvel", ReleaseYear = 2019, UniverseTime = "1995", TmdbId = 299537 }
            ]
        }, CancellationToken.None);
        Assert.Equal(LibraryOperationStatus.Ok, created.Status);

        var resolved = await listSvc.ResolveListAsync(bob, created.Value!.Id, CancellationToken.None);
        Assert.Equal(2, resolved.Value!.ResolvedEntries.Count);
        Assert.Equal(1, resolved.Value.AvailableCount);
        Assert.Equal(movie.Id, resolved.Value.ResolvedEntries[0].ResolvedItemId);
        Assert.False(resolved.Value.ResolvedEntries[1].IsAvailable);

        // Smart list evaluation
        var smart = await listSvc.CreateListAsync(alice, new SaveListRequest
        {
            Name = "Kurze Action-Filme",
            Kind = "Smart",
            SmartFilter = new SmartListFilterDto { IncludeItemTypes = ["Movie"], MaxRuntimeMinutes = 130, UnplayedOnly = true }
        }, CancellationToken.None);
        var smartResolved = await listSvc.ResolveListAsync(alice, smart.Value!.Id, CancellationToken.None);
        Assert.Single(smartResolved.Value!.ResolvedEntries);

        // Book highlights CRDT merge + Markdown export
        var hId = Guid.NewGuid();
        var t1 = new DateTimeOffset(2026, 12, 13, 18, 0, 0, TimeSpan.Zero);
        await syncSvc.MergeBookHighlightsAsync(alice, book.Id, new MergeBookHighlightsRequest
        {
            Highlights = [new BookHighlightDto { Id = hId, Locator = "ch1:10", Quote = "Furcht ist der Geistestöter.", Note = "Stark!", ChapterTitle = "Kapitel 1", UpdatedAtUtc = t1 }]
        }, CancellationToken.None);

        var md = await syncSvc.ExportBookHighlightsMarkdownAsync(alice, book.Id, CancellationToken.None);
        Assert.Contains("# Dune", md.Value);
        Assert.Contains("> Furcht ist der Geistestöter.", md.Value);

        // Tombstone merge deletes highlight when newer
        var merged = await syncSvc.MergeBookHighlightsAsync(alice, book.Id, new MergeBookHighlightsRequest
        {
            Highlights = [new BookHighlightDto { Id = hId, Locator = "ch1:10", Quote = "", Note = "", Deleted = true, UpdatedAtUtc = t1.AddMinutes(5) }]
        }, CancellationToken.None);
        Assert.True(merged.Value!.Highlights[0].Deleted);

        // Profile namespace sync
        using var doc = JsonDocument.Parse("{\"series-1\":{\"audio\":\"deu\"}}");
        var savedNs = await syncSvc.SaveNamespaceAsync(alice, "trackMemory", new UpdateProfileNamespaceRequest { Payload = doc.RootElement.Clone() }, CancellationToken.None);
        Assert.Equal(LibraryOperationStatus.Ok, savedNs.Status);
        var loadedNs = await syncSvc.GetNamespaceAsync(alice, "trackMemory", CancellationToken.None);
        Assert.Contains("deu", loadedNs.Value!.Payload.GetRawText());
    }
}
