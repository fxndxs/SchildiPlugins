using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiSocial.Configuration;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Services;
using Jellyfin.Plugin.SchildiSocial.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiSocial.Tests;

internal sealed class StaticSocialConfig(PluginConfiguration cfg) : ISocialConfigurationProvider
{
    public PluginConfiguration Current => cfg;
    public string PluginVersion => "2.0.0";
}

internal sealed class TempSocialPath : IPluginDataPathProvider, IDisposable
{
    public TempSocialPath()
    {
        DataDirectoryPath = Path.Combine(Path.GetTempPath(), $"schildi-social-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(DataDirectoryPath);
    }

    public string DataDirectoryPath { get; }
    public void Dispose() { try { if (Directory.Exists(DataDirectoryPath)) Directory.Delete(DataDirectoryPath, true); } catch { } }
}

public sealed class SocialAndMomentsTests
{
    private static User MakeUser(string name, bool admin = false)
    {
        var u = new User(name, "default", "default");
        u.Permissions.Add(new Permission(PermissionKind.IsAdministrator, admin));
        u.Permissions.Add(new Permission(PermissionKind.IsDisabled, false));
        u.Permissions.Add(new Permission(PermissionKind.IsHidden, false));
        return u;
    }

    [Fact]
    public async Task ReactionsCommentsMomentsPostCreditsAndBookQuotes_WorkEndToEnd()
    {
        using var path = new TempSocialPath();
        using var commentStore = new JsonCommentStore(path);
        using var momentStore = new JsonMomentStore(path);
        using var prefsStore = new JsonSocialPreferencesStore(path);
        var cfg = new StaticSocialConfig(new PluginConfiguration());

        var admin = MakeUser("Alex", admin: true);
        var lisa = MakeUser("Lisa");
        var movie = new Movie { Id = Guid.NewGuid(), Name = "Interstellar", ProductionYear = 2014, RunTimeTicks = TimeSpan.FromMinutes(169).Ticks };
        var book = new Book { Id = Guid.NewGuid(), Name = "Dune", ProductionYear = 1965 };

        var users = new Mock<IUserManager>();
        users.Setup(u => u.GetUsers()).Returns([admin, lisa]);
        users.Setup(u => u.GetUserById(admin.Id)).Returns(admin);
        users.Setup(u => u.GetUserById(lisa.Id)).Returns(lisa);

        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemById<BaseItem>(movie.Id, It.IsAny<User>())).Returns(movie);
        library.Setup(l => l.GetItemById<BaseItem>(book.Id, It.IsAny<User>())).Returns(book);
        library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([movie]);

        var userData = new Mock<IUserDataManager>();
        userData.Setup(d => d.GetUserData(lisa, movie)).Returns(new UserItemData { Key = "k", IsFavorite = true, Likes = true, PlayCount = 2 });
        userData.Setup(d => d.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), lisa))
            .Returns(new Dictionary<Guid, UserItemData> { [movie.Id] = new() { Key = "k", IsFavorite = true, Likes = true, PlayCount = 2 } });

        var reactions = new ReactionService(users.Object, library.Object, userData.Object, commentStore, momentStore, prefsStore, cfg);
        var comments = new CommentService(users.Object, library.Object, commentStore, cfg);
        var moments = new MomentService(users.Object, library.Object, momentStore, cfg);

        // Create comment
        var cmt = await comments.CreateCommentAsync(lisa, movie.Id, new SaveCommentRequest { Text = "Grandios!", IsSpoiler = false }, CancellationToken.None);
        Assert.Equal(SocialOperationStatus.Ok, cmt.Status);

        // Create moments: HomeTheaterDemo + PostCredits + private moment
        var demo = await moments.CreateMomentAsync(lisa, movie.Id, new SaveMomentRequest
        {
            Title = "Docking-Szene",
            Category = "HomeTheaterDemo",
            StartPositionTicks = TimeSpan.FromMinutes(130).Ticks,
            IsShared = true
        }, CancellationToken.None);
        var post = await moments.CreateMomentAsync(admin, movie.Id, new SaveMomentRequest
        {
            Title = "Abspannszene",
            Category = "PostCredits",
            StartPositionTicks = TimeSpan.FromMinutes(165).Ticks,
            IsShared = true
        }, CancellationToken.None);
        await moments.CreateMomentAsync(lisa, movie.Id, new SaveMomentRequest
        {
            Title = "Private Notiz",
            Category = "FavoriteScene",
            StartPositionTicks = TimeSpan.FromMinutes(20).Ticks,
            IsShared = false
        }, CancellationToken.None);

        Assert.Equal(SocialOperationStatus.Ok, demo.Status);
        Assert.Equal(SocialOperationStatus.Ok, post.Status);

        // Admin sets custom chapter labels
        await moments.SetChapterLabelsAsync(admin, movie.Id, new SetChapterLabelsRequest
        {
            Labels = [new ChapterLabelDto { ChapterIndex = 0, Name = "Staub und Kornfelder" }]
        }, CancellationToken.None);

        // Admin sees shared moments (2, NOT Lisa's private one), post-credits flag, and chapter label
        var fetchedMoments = await moments.GetItemMomentsAsync(admin, movie.Id, CancellationToken.None);
        Assert.Equal(2, fetchedMoments.Value!.Moments.Count);
        Assert.True(fetchedMoments.Value.HasPostCredits);
        Assert.Equal(TimeSpan.FromMinutes(165).Ticks, fetchedMoments.Value.FirstPostCreditsTicks);
        Assert.Single(fetchedMoments.Value.ChapterLabels);

        // Demo reel lists the HomeTheaterDemo scene
        var reel = await moments.GetDemoReelAsync(admin, CancellationToken.None);
        Assert.Single(reel);
        Assert.Equal("Interstellar", reel[0].ItemName);

        // Reactions + popularity
        var social = await reactions.GetItemSocialAsync(admin, movie.Id, includeSelf: false, newestCommentsFirst: true, CancellationToken.None);
        Assert.Equal(1, social.Value!.Counts.FavoriteCount);
        Assert.Equal(1, social.Value.Counts.CommentCount);
        Assert.Equal(2, social.Value.Counts.MomentCount);

        var popular = await reactions.GetPopularAsync(admin, 10, null, includeSelf: true, CancellationToken.None);
        Assert.Single(popular);
        Assert.True(popular[0].StreamedHours > 5.0);

        // Book-club quote
        var quote = await moments.CreateBookQuoteAsync(lisa, book.Id, new CreateBookQuoteRequest
        {
            QuoteText = "Ich darf keine Furcht kennen.",
            LocationLabel = "Kapitel 1"
        }, CancellationToken.None);
        Assert.Equal(SocialOperationStatus.Ok, quote.Status);
        var quotes = await moments.GetBookQuotesAsync(admin, book.Id, CancellationToken.None);
        Assert.Single(quotes.Value!);
    }

    [Fact]
    public async Task CommentsOfTheFormerSchildiRatingPlugin_AreImportedOnce()
    {
        // Jellyfin legt Plugin-Daten unter plugins/<Assembly-Name> ab – die alten Kommentare liegen nebenan.
        var root = Path.Combine(Path.GetTempPath(), $"schildi-legacy-{Guid.NewGuid():N}");
        var legacyDir = Path.Combine(root, "Jellyfin.Plugin.SchildiRating");
        Directory.CreateDirectory(legacyDir);
        try
        {
            var item = Guid.NewGuid();
            var oldId = Guid.NewGuid();
            await File.WriteAllTextAsync(Path.Combine(legacyDir, "comments.json"), $$"""
                [{ "id": "{{oldId}}", "itemId": "{{item}}", "userId": "{{Guid.NewGuid()}}",
                   "text": "Alter Kommentar", "isSpoiler": false, "createdAtUtc": "2026-12-01T20:00:00+00:00" }]
                """);
            var path = new FixedPath(Path.Combine(root, "Jellyfin.Plugin.SchildiSocial"));

            using (var store = new JsonCommentStore(path))
            {
                await store.AddAsync(new CommentRecord { Id = Guid.NewGuid(), ItemId = item, Text = "Neu", CreatedAtUtc = DateTimeOffset.UtcNow }, CancellationToken.None);
                var all = await store.GetByItemIdAsync(item, newestFirst: false, CancellationToken.None);
                Assert.Equal(["Alter Kommentar", "Neu"], all.Select(c => c.Text));
            }

            // Zweiter Start: nichts doppelt, auch wenn die alte Datei noch da ist.
            using (var store = new JsonCommentStore(path))
            {
                Assert.Equal(2, (await store.GetByItemIdAsync(item, newestFirst: false, CancellationToken.None)).Count);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class FixedPath(string dir) : IPluginDataPathProvider
    {
        public string DataDirectoryPath => dir;
    }
}
