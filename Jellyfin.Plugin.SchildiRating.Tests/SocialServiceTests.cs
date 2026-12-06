using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiRating.Configuration;
using Jellyfin.Plugin.SchildiRating.Models;
using Jellyfin.Plugin.SchildiRating.Services;
using Jellyfin.Plugin.SchildiRating.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiRating.Tests;

public sealed class SocialServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly Mock<IUserManager> _userManager = new();
    private readonly Mock<ILibraryManager> _libraryManager = new();
    private readonly Mock<IUserDataManager> _userDataManager = new();
    private readonly JsonCommentStore _commentStore;
    private readonly JsonUserPreferencesStore _preferencesStore;
    private readonly TestConfigProvider _configProvider = new();
    private readonly SocialService _service;

    public SocialServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"SocialServiceTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);

        var pathProvider = new TestDataPathProvider(_tempDir);
        _commentStore = new JsonCommentStore(pathProvider, NullLogger<JsonCommentStore>.Instance);
        _preferencesStore = new JsonUserPreferencesStore(pathProvider, NullLogger<JsonUserPreferencesStore>.Instance);

        _service = new SocialService(
            _userManager.Object,
            _libraryManager.Object,
            _userDataManager.Object,
            _commentStore,
            _preferencesStore,
            _configProvider);
    }

    public void Dispose()
    {
        _commentStore.Dispose();
        _preferencesStore.Dispose();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task GetItemSocial_SharesNativeFavoritesAndLikes_ExcludesSelfByDefault_AndDeduplicatesPositiveCount()
    {
        var alice = CreateUser("Alice", imageTag: "tag-alice");
        var bob = CreateUser("Bob", imageTag: "tag-bob");
        var carol = CreateUser("Carol", imageTag: "tag-carol");
        var disabled = CreateUser("DisabledUser", isDisabled: true);
        var movie = CreateMovie("Inception", 2010);

        SetupUsers(alice, bob, carol, disabled);
        _libraryManager.Setup(m => m.GetItemById<BaseItem>(movie.Id, alice)).Returns(movie);

        // Alice (self) favorited it
        _userDataManager.Setup(m => m.GetUserData(alice, movie))
            .Returns(new UserItemData { Key = "k", IsFavorite = true, Likes = true });
        // Bob both favorited AND liked it (should count as 1 distinct positive user!)
        _userDataManager.Setup(m => m.GetUserData(bob, movie))
            .Returns(new UserItemData { Key = "k", IsFavorite = true, Likes = true });
        // Carol disliked it (ShareDislikesByDefault is false -> should be omitted)
        _userDataManager.Setup(m => m.GetUserData(carol, movie))
            .Returns(new UserItemData { Key = "k", IsFavorite = false, Likes = false });
        // Disabled user favorited it -> must never be shown
        _userDataManager.Setup(m => m.GetUserData(disabled, movie))
            .Returns(new UserItemData { Key = "k", IsFavorite = true });

        var result = await _service.GetItemSocialAsync(alice, movie.Id, includeSelf: false, newestCommentsFirst: true, CancellationToken.None);

        Assert.Equal(SocialOperationStatus.Ok, result.Status);
        var dto = result.Value!;
        Assert.Single(dto.FavoritedBy);
        Assert.Equal("Bob", dto.FavoritedBy[0].UserName);
        Assert.Equal("tag-bob", dto.FavoritedBy[0].PrimaryImageTag);
        Assert.Single(dto.LikedBy);
        Assert.Empty(dto.DislikedBy);
        Assert.Single(dto.Reactions);
        Assert.Equal(1, dto.Counts.FavoriteCount);
        Assert.Equal(1, dto.Counts.LikeCount);
        Assert.Equal(0, dto.Counts.DislikeCount);
        Assert.Equal(1, dto.Counts.PositiveUserCount);

        // With includeSelf = true and ShareDislikesByDefault = true
        _configProvider.Current.ShareDislikesByDefault = true;
        var withSelfAndDislikes = await _service.GetItemSocialAsync(alice, movie.Id, includeSelf: true, newestCommentsFirst: true, CancellationToken.None);
        Assert.Equal(2, withSelfAndDislikes.Value!.Counts.FavoriteCount);
        Assert.Equal(2, withSelfAndDislikes.Value.Counts.PositiveUserCount);
        Assert.Single(withSelfAndDislikes.Value.DislikedBy);
        Assert.Equal("Carol", withSelfAndDislikes.Value.DislikedBy[0].UserName);
    }

    [Fact]
    public async Task GetItemSocial_RespectsUserPrivacyOverrides_AndHiddenUserSetting()
    {
        var alice = CreateUser("Alice");
        var bob = CreateUser("Bob");
        var hidden = CreateUser("HiddenFamily", isHidden: true);
        var movie = CreateMovie("Interstellar", 2014);

        SetupUsers(alice, bob, hidden);
        _libraryManager.Setup(m => m.GetItemById<BaseItem>(movie.Id, alice)).Returns(movie);
        _userDataManager.Setup(m => m.GetUserData(bob, movie))
            .Returns(new UserItemData { Key = "k", IsFavorite = true, Likes = true });
        _userDataManager.Setup(m => m.GetUserData(hidden, movie))
            .Returns(new UserItemData { Key = "k", IsFavorite = true });

        // Bob opts out of sharing favorites, keeps likes shared
        await _service.UpdateUserPreferencesAsync(bob, new UpdateUserSocialPreferencesRequestDto
        {
            ShareFavorites = false,
            ShareLikes = true
        }, CancellationToken.None);

        // By default ExcludeHiddenUsers = false, so HiddenFamily IS included
        var resultDefault = await _service.GetItemSocialAsync(alice, movie.Id, includeSelf: false, newestCommentsFirst: true, CancellationToken.None);
        Assert.Single(resultDefault.Value!.FavoritedBy);
        Assert.Equal("HiddenFamily", resultDefault.Value.FavoritedBy[0].UserName);
        Assert.Single(resultDefault.Value.LikedBy);
        Assert.Equal("Bob", resultDefault.Value.LikedBy[0].UserName);

        // When admin sets ExcludeHiddenUsers = true, HiddenFamily is excluded
        _configProvider.Current.ExcludeHiddenUsers = true;
        var resultExcluded = await _service.GetItemSocialAsync(alice, movie.Id, includeSelf: false, newestCommentsFirst: true, CancellationToken.None);
        Assert.Empty(resultExcluded.Value!.FavoritedBy);
        Assert.Single(resultExcluded.Value.LikedBy);
    }

    [Fact]
    public async Task GetItemSocial_ReturnsNotFound_WhenItemNotVisibleToUser()
    {
        var alice = CreateUser("Alice");
        var secretItemId = Guid.NewGuid();
        _libraryManager.Setup(m => m.GetItemById<BaseItem>(secretItemId, alice)).Returns((BaseItem?)null);

        var result = await _service.GetItemSocialAsync(alice, secretItemId, false, true, CancellationToken.None);

        Assert.Equal(SocialOperationStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task GetItemsBatch_UsesNativeBatchApi_AndOmitsInvisibleItems()
    {
        var alice = CreateUser("Alice");
        var bob = CreateUser("Bob");
        var movie1 = CreateMovie("Dune", 2021);
        var movie2 = CreateMovie("Arrival", 2016);
        var hiddenMovieId = Guid.NewGuid();

        SetupUsers(alice, bob);
        _libraryManager.Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == alice)))
            .Returns([movie1, movie2]);

        _userDataManager.Setup(m => m.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), bob))
            .Returns(new Dictionary<Guid, UserItemData>
            {
                [movie1.Id] = new() { Key = "k1", IsFavorite = true },
                [movie2.Id] = new() { Key = "k2", Likes = true }
            });

        var result = await _service.GetItemsBatchAsync(alice, new BatchSocialRequestDto
        {
            ItemIds = [movie1.Id, movie2.Id, hiddenMovieId],
            IncludeSelf = false,
            IncludeComments = false
        }, CancellationToken.None);

        Assert.Equal(SocialOperationStatus.Ok, result.Status);
        Assert.Equal(2, result.Value!.TotalRecordCount);
        Assert.DoesNotContain(result.Value.Items, x => x.ItemId == hiddenMovieId);

        var duneSummary = Assert.Single(result.Value.Items, x => x.ItemId == movie1.Id);
        Assert.Equal(1, duneSummary.Counts.FavoriteCount);
        Assert.Null(duneSummary.Comments);

        var arrivalSummary = Assert.Single(result.Value.Items, x => x.ItemId == movie2.Id);
        Assert.Equal(1, arrivalSummary.Counts.LikeCount);

        _userDataManager.Verify(m => m.GetUserDataBatch(It.IsAny<IReadOnlyList<BaseItem>>(), bob), Times.Once);
    }

    [Fact]
    public async Task Comments_Lifecycle_Permissions_And_AdminModeration()
    {
        var alice = CreateUser("Alice");
        var bob = CreateUser("Bob");
        var admin = CreateUser("Admin", isAdmin: true);
        var movie = CreateMovie("The Matrix", 1999);

        SetupUsers(alice, bob, admin);
        _libraryManager.Setup(m => m.GetItemById<BaseItem>(movie.Id, It.IsAny<User>())).Returns(movie);

        // Create
        var created = await _service.CreateCommentAsync(alice, movie.Id, new CreateCommentRequestDto
        {
            Text = "  Absoluter Klassiker!  ",
            IsSpoiler = false
        }, CancellationToken.None);

        Assert.Equal(SocialOperationStatus.Ok, created.Status);
        Assert.Equal("Absoluter Klassiker!", created.Value!.Text);
        Assert.True(created.Value.IsOwnComment);
        Assert.True(created.Value.CanEdit);
        Assert.True(created.Value.CanDelete);

        // Bob cannot edit or delete Alice's comment
        var bobEdit = await _service.UpdateCommentAsync(bob, created.Value.Id, new UpdateCommentRequestDto
        {
            Text = "Hacked"
        }, CancellationToken.None);
        Assert.Equal(SocialOperationStatus.Forbidden, bobEdit.Status);

        var bobDelete = await _service.DeleteCommentAsync(bob, created.Value.Id, CancellationToken.None);
        Assert.Equal(SocialOperationStatus.Forbidden, bobDelete.Status);

        // Admin cannot edit Alice's text, but CAN delete it
        var adminEdit = await _service.UpdateCommentAsync(admin, created.Value.Id, new UpdateCommentRequestDto
        {
            Text = "Admin rewrite"
        }, CancellationToken.None);
        Assert.Equal(SocialOperationStatus.Forbidden, adminEdit.Status);

        // Alice edits her own comment
        var aliceEdit = await _service.UpdateCommentAsync(alice, created.Value.Id, new UpdateCommentRequestDto
        {
            Text = "Spoiler: Die rote Pille!",
            IsSpoiler = true
        }, CancellationToken.None);
        Assert.Equal(SocialOperationStatus.Ok, aliceEdit.Status);
        Assert.True(aliceEdit.Value!.IsSpoiler);
        Assert.NotNull(aliceEdit.Value.UpdatedAtUtc);

        // Admin views comments -> CanEdit=false, CanDelete=true
        var adminList = await _service.GetItemCommentsAsync(admin, movie.Id, newestFirst: true, CancellationToken.None);
        Assert.Single(adminList.Value!);
        Assert.False(adminList.Value![0].CanEdit);
        Assert.True(adminList.Value[0].CanDelete);

        // Admin deletes Alice's comment
        var adminDelete = await _service.DeleteCommentAsync(admin, created.Value.Id, CancellationToken.None);
        Assert.Equal(SocialOperationStatus.Ok, adminDelete.Status);

        var afterDelete = await _service.GetItemCommentsAsync(alice, movie.Id, newestFirst: true, CancellationToken.None);
        Assert.Empty(afterDelete.Value!);
    }

    [Fact]
    public async Task GetRecentComments_FiltersToVisibleItems_AndIncludesEpisodeSeriesContext()
    {
        var alice = CreateUser("Alice");
        var bob = CreateUser("Bob");
        var seriesId = Guid.NewGuid();
        var episode = new Episode
        {
            Id = Guid.NewGuid(),
            Name = "Pilot",
            SeriesName = "Severance",
            SeriesId = seriesId,
            ProductionYear = 2022
        };
        var hiddenMovie = CreateMovie("Restricted", 2025);

        SetupUsers(alice, bob);
        _libraryManager.Setup(m => m.GetItemById<BaseItem>(episode.Id, bob)).Returns(episode);
        _libraryManager.Setup(m => m.GetItemById<BaseItem>(hiddenMovie.Id, bob)).Returns(hiddenMovie);

        await _service.CreateCommentAsync(bob, episode.Id, new CreateCommentRequestDto { Text = "Mega Pilot!" }, CancellationToken.None);
        await _service.CreateCommentAsync(bob, hiddenMovie.Id, new CreateCommentRequestDto { Text = "Hidden!" }, CancellationToken.None);

        // Alice can only see the episode, not hiddenMovie
        _libraryManager.Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == alice)))
            .Returns([episode]);

        var recent = await _service.GetRecentCommentsAsync(alice, 10, null, CancellationToken.None);

        Assert.Single(recent);
        Assert.Equal("Pilot", recent[0].ItemName);
        Assert.Equal("Episode", recent[0].ItemType);
        Assert.Equal("Severance", recent[0].SeriesName);
        Assert.Equal(seriesId, recent[0].SeriesId);
        Assert.Equal("Mega Pilot!", recent[0].Comment.Text);
    }

    [Fact]
    public async Task GetPopularItems_AggregatesNativeFavoritesAndLikes_AndRanksByDistinctUsers()
    {
        var alice = CreateUser("Alice");
        var bob = CreateUser("Bob");
        var carol = CreateUser("Carol");
        var movieA = CreateMovie("Movie A", 2020);
        var movieB = CreateMovie("Movie B", 2021);

        SetupUsers(alice, bob, carol);

        // Bob favorited A & B; Carol liked B -> Movie B has 2 distinct users, Movie A has 1
        _libraryManager.Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == bob && q.IsFavorite == true)))
            .Returns([movieA, movieB]);
        _libraryManager.Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == bob && q.IsLiked == true)))
            .Returns([]);
        _libraryManager.Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == carol && q.IsFavorite == true)))
            .Returns([]);
        _libraryManager.Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == carol && q.IsLiked == true)))
            .Returns([movieB]);
        _libraryManager.Setup(m => m.GetItemList(It.Is<InternalItemsQuery>(q => q.User == alice && q.ItemIds != null && q.ItemIds.Length > 0)))
            .Returns([movieA, movieB]);

        var popular = await _service.GetPopularItemsAsync(alice, 10, [BaseItemKind.Movie], includeSelf: false, CancellationToken.None);

        Assert.Equal(2, popular.Count);
        Assert.Equal(movieB.Id, popular[0].ItemId);
        Assert.Equal(2, popular[0].Counts.PositiveUserCount);
        Assert.Equal(movieA.Id, popular[1].ItemId);
        Assert.Equal(1, popular[1].Counts.PositiveUserCount);
    }

    [Fact]
    public async Task UpdatePreferences_IsForbidden_WhenAdminDisablesOverrides()
    {
        var alice = CreateUser("Alice");
        _configProvider.Current.AllowUserPrivacyOverrides = false;

        var result = await _service.UpdateUserPreferencesAsync(alice, new UpdateUserSocialPreferencesRequestDto
        {
            ShareFavorites = false
        }, CancellationToken.None);

        Assert.Equal(SocialOperationStatus.Forbidden, result.Status);
    }

    private void SetupUsers(params User[] users)
    {
        _userManager.Setup(m => m.GetUsers()).Returns(users);
        foreach (var u in users)
        {
            _userManager.Setup(m => m.GetUserById(u.Id)).Returns(u);
        }
    }

    private User CreateUser(
        string name,
        bool isAdmin = false,
        bool isDisabled = false,
        bool isHidden = false,
        string? imageTag = null)
    {
        var user = new User(name, "default", "default");
        user.SetPermission(PermissionKind.IsAdministrator, isAdmin);
        user.SetPermission(PermissionKind.IsDisabled, isDisabled);
        user.SetPermission(PermissionKind.IsHidden, isHidden);

        _userManager.Setup(m => m.GetUserDto(user, null))
            .Returns(new UserDto
            {
                Id = user.Id,
                Name = user.Username,
                PrimaryImageTag = imageTag
            });

        return user;
    }

    private static Movie CreateMovie(string name, int year) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        ProductionYear = year
    };

    private sealed class TestDataPathProvider(string path) : IPluginDataPathProvider
    {
        public string DataDirectoryPath => path;
    }

    private sealed class TestConfigProvider : ISocialConfigurationProvider
    {
        public PluginConfiguration Current { get; } = new();

        public string PluginVersion => "1.0.0";
    }
}
