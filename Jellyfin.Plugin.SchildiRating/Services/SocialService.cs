using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiRating.Configuration;
using Jellyfin.Plugin.SchildiRating.Models;
using Jellyfin.Plugin.SchildiRating.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiRating.Services;

/// <summary>
/// Implements SchildiRating queries and comment workflows using Jellyfin's native user, library, and user-data managers.
/// </summary>
public sealed class SocialService : ISocialService
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly ICommentStore _commentStore;
    private readonly IUserPreferencesStore _preferencesStore;
    private readonly ISocialConfigurationProvider _configProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SocialService"/> class.
    /// </summary>
    public SocialService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        ICommentStore commentStore,
        IUserPreferencesStore preferencesStore,
        ISocialConfigurationProvider configProvider)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _commentStore = commentStore;
        _preferencesStore = preferencesStore;
        _configProvider = configProvider;
    }

    /// <inheritdoc />
    public SocialPluginInfoDto GetPluginInfo()
    {
        var config = _configProvider.Current;
        return new SocialPluginInfoDto
        {
            PluginName = "SchildiRating",
            Version = _configProvider.PluginVersion,
            ShareFavoritesByDefault = config.ShareFavoritesByDefault,
            ShareLikesByDefault = config.ShareLikesByDefault,
            ShareDislikesByDefault = config.ShareDislikesByDefault,
            CommentsEnabled = config.EnableComments,
            AllowUserPrivacyOverrides = config.AllowUserPrivacyOverrides,
            MaxCommentLength = config.GetEffectiveMaxCommentLength(),
            MaxBatchSize = config.GetEffectiveMaxBatchSize()
        };
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<ItemSocialResponseDto>> GetItemSocialAsync(
        User currentUser,
        Guid itemId,
        bool includeSelf,
        bool newestCommentsFirst,
        CancellationToken cancellationToken)
    {
        var item = _libraryManager.GetItemById<BaseItem>(itemId, currentUser);
        if (item is null)
        {
            return SocialOperationResult<ItemSocialResponseDto>.NotFound("Item not found.");
        }

        var config = _configProvider.Current;
        var allUsers = _userManager.GetUsers().ToList();
        var userDtoLookup = BuildUserDtoLookup(allUsers);
        var allPreferences = await _preferencesStore.GetAllAsync(cancellationToken).ConfigureAwait(false);

        var favoritedBy = new List<SocialUserDto>();
        var likedBy = new List<SocialUserDto>();
        var dislikedBy = new List<SocialUserDto>();
        var reactions = new List<UserReactionDto>();

        foreach (var candidate in GetEligibleReactionUsers(allUsers, currentUser, includeSelf, config))
        {
            var effective = ResolveEffectiveFlags(candidate.Id, allPreferences, config);
            if (!effective.ShareAny)
            {
                continue;
            }

            var userData = _userDataManager.GetUserData(candidate, item);
            if (userData is null)
            {
                continue;
            }

            CollectUserReaction(
                candidate,
                userDtoLookup,
                userData,
                effective,
                favoritedBy,
                likedBy,
                dislikedBy,
                reactions);
        }

        IReadOnlyList<ItemCommentDto> comments = [];
        if (config.EnableComments)
        {
            var rawComments = await _commentStore
                .GetByItemIdAsync(item.Id, newestCommentsFirst, cancellationToken)
                .ConfigureAwait(false);
            comments = MapVisibleComments(rawComments, currentUser, allUsers, userDtoLookup, config);
        }

        var positiveCount = reactions.Count(r => r.IsFavorite || r.Likes == true);

        return SocialOperationResult<ItemSocialResponseDto>.Ok(new ItemSocialResponseDto
        {
            ItemId = item.Id,
            FavoritedBy = favoritedBy,
            LikedBy = likedBy,
            DislikedBy = dislikedBy,
            Reactions = reactions,
            Comments = comments,
            Counts = new ItemSocialCountsDto
            {
                FavoriteCount = favoritedBy.Count,
                LikeCount = likedBy.Count,
                DislikeCount = dislikedBy.Count,
                PositiveUserCount = positiveCount,
                CommentCount = comments.Count
            }
        });
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<BatchSocialResponseDto>> GetItemsBatchAsync(
        User currentUser,
        BatchSocialRequestDto request,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var maxBatchSize = config.GetEffectiveMaxBatchSize();

        if (request.ItemIds is null)
        {
            return SocialOperationResult<BatchSocialResponseDto>.BadRequest("itemIds is required.");
        }

        var distinctIds = request.ItemIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        if (distinctIds.Length > maxBatchSize)
        {
            return SocialOperationResult<BatchSocialResponseDto>.BadRequest(
                $"A maximum of {maxBatchSize} item IDs may be requested per batch.");
        }

        if (distinctIds.Length == 0)
        {
            return SocialOperationResult<BatchSocialResponseDto>.Ok(new BatchSocialResponseDto());
        }

        var visibleItems = _libraryManager.GetItemList(new InternalItemsQuery(currentUser)
        {
            ItemIds = distinctIds,
            Recursive = true
        });

        if (visibleItems.Count == 0)
        {
            return SocialOperationResult<BatchSocialResponseDto>.Ok(new BatchSocialResponseDto());
        }

        var allUsers = _userManager.GetUsers().ToList();
        var userDtoLookup = BuildUserDtoLookup(allUsers);
        var allPreferences = await _preferencesStore.GetAllAsync(cancellationToken).ConfigureAwait(false);

        var accumulators = visibleItems.ToDictionary(
            i => i.Id,
            i => new ItemAccumulator(i.Id));

        foreach (var candidate in GetEligibleReactionUsers(allUsers, currentUser, request.IncludeSelf, config))
        {
            var effective = ResolveEffectiveFlags(candidate.Id, allPreferences, config);
            if (!effective.ShareAny)
            {
                continue;
            }

            var batchData = _userDataManager.GetUserDataBatch(visibleItems, candidate);
            if (batchData is null || batchData.Count == 0)
            {
                continue;
            }

            foreach (var item in visibleItems)
            {
                if (!batchData.TryGetValue(item.Id, out var userData) || userData is null)
                {
                    continue;
                }

                var acc = accumulators[item.Id];
                CollectUserReaction(
                    candidate,
                    userDtoLookup,
                    userData,
                    effective,
                    acc.FavoritedBy,
                    acc.LikedBy,
                    acc.DislikedBy,
                    acc.Reactions);
            }
        }

        var visibleIds = visibleItems.Select(i => i.Id).ToArray();
        IReadOnlyDictionary<Guid, IReadOnlyList<CommentRecord>> commentsByItem =
            config.EnableComments
                ? await _commentStore.GetByItemIdsAsync(visibleIds, cancellationToken).ConfigureAwait(false)
                : new Dictionary<Guid, IReadOnlyList<CommentRecord>>();

        var result = new List<ItemSocialSummaryDto>(visibleItems.Count);
        foreach (var item in visibleItems)
        {
            var acc = accumulators[item.Id];
            IReadOnlyList<ItemCommentDto> mappedComments = [];

            if (config.EnableComments && commentsByItem.TryGetValue(item.Id, out var rawComments))
            {
                mappedComments = MapVisibleComments(rawComments, currentUser, allUsers, userDtoLookup, config);
            }

            result.Add(new ItemSocialSummaryDto
            {
                ItemId = item.Id,
                FavoritedBy = acc.FavoritedBy,
                LikedBy = acc.LikedBy,
                DislikedBy = acc.DislikedBy,
                Reactions = acc.Reactions,
                Comments = request.IncludeComments ? mappedComments : null,
                Counts = new ItemSocialCountsDto
                {
                    FavoriteCount = acc.FavoritedBy.Count,
                    LikeCount = acc.LikedBy.Count,
                    DislikeCount = acc.DislikedBy.Count,
                    PositiveUserCount = acc.Reactions.Count(r => r.IsFavorite || r.Likes == true),
                    CommentCount = mappedComments.Count
                }
            });
        }

        return SocialOperationResult<BatchSocialResponseDto>.Ok(new BatchSocialResponseDto
        {
            Items = result
        });
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<IReadOnlyList<ItemCommentDto>>> GetItemCommentsAsync(
        User currentUser,
        Guid itemId,
        bool newestFirst,
        CancellationToken cancellationToken)
    {
        var item = _libraryManager.GetItemById<BaseItem>(itemId, currentUser);
        if (item is null)
        {
            return SocialOperationResult<IReadOnlyList<ItemCommentDto>>.NotFound("Item not found.");
        }

        var config = _configProvider.Current;
        if (!config.EnableComments)
        {
            return SocialOperationResult<IReadOnlyList<ItemCommentDto>>.Ok([]);
        }

        var allUsers = _userManager.GetUsers().ToList();
        var userDtoLookup = BuildUserDtoLookup(allUsers);
        var rawComments = await _commentStore
            .GetByItemIdAsync(item.Id, newestFirst, cancellationToken)
            .ConfigureAwait(false);

        var mapped = MapVisibleComments(rawComments, currentUser, allUsers, userDtoLookup, config);
        return SocialOperationResult<IReadOnlyList<ItemCommentDto>>.Ok(mapped);
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<ItemCommentDto>> CreateCommentAsync(
        User currentUser,
        Guid itemId,
        CreateCommentRequestDto request,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableComments)
        {
            return SocialOperationResult<ItemCommentDto>.Forbidden("Comments are disabled on this server.");
        }

        var validationError = ValidateCommentText(request.Text, config, out var normalizedText);
        if (validationError is not null)
        {
            return SocialOperationResult<ItemCommentDto>.BadRequest(validationError);
        }

        var item = _libraryManager.GetItemById<BaseItem>(itemId, currentUser);
        if (item is null)
        {
            return SocialOperationResult<ItemCommentDto>.NotFound("Item not found.");
        }

        var record = new CommentRecord
        {
            Id = Guid.NewGuid(),
            ItemId = item.Id,
            UserId = currentUser.Id,
            Text = normalizedText,
            IsSpoiler = request.IsSpoiler,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = null
        };

        var saved = await _commentStore.AddAsync(record, cancellationToken).ConfigureAwait(false);
        var authorDto = BuildSingleUserDto(currentUser);
        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);

        return SocialOperationResult<ItemCommentDto>.Ok(MapComment(saved, authorDto, currentUser.Id, isAdmin));
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<ItemCommentDto>> UpdateCommentAsync(
        User currentUser,
        Guid commentId,
        UpdateCommentRequestDto request,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableComments)
        {
            return SocialOperationResult<ItemCommentDto>.Forbidden("Comments are disabled on this server.");
        }

        var validationError = ValidateCommentText(request.Text, config, out var normalizedText);
        if (validationError is not null)
        {
            return SocialOperationResult<ItemCommentDto>.BadRequest(validationError);
        }

        var existing = await _commentStore.GetByIdAsync(commentId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return SocialOperationResult<ItemCommentDto>.NotFound("Comment not found.");
        }

        if (existing.UserId != currentUser.Id)
        {
            return SocialOperationResult<ItemCommentDto>.Forbidden("You can only edit your own comments.");
        }

        var item = _libraryManager.GetItemById<BaseItem>(existing.ItemId, currentUser);
        if (item is null)
        {
            return SocialOperationResult<ItemCommentDto>.NotFound("Item not found.");
        }

        var updated = await _commentStore
            .UpdateAsync(commentId, normalizedText, request.IsSpoiler, DateTimeOffset.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        if (updated is null)
        {
            return SocialOperationResult<ItemCommentDto>.NotFound("Comment not found.");
        }

        var authorDto = BuildSingleUserDto(currentUser);
        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);

        return SocialOperationResult<ItemCommentDto>.Ok(MapComment(updated, authorDto, currentUser.Id, isAdmin));
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<bool>> DeleteCommentAsync(
        User currentUser,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        var existing = await _commentStore.GetByIdAsync(commentId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return SocialOperationResult<bool>.NotFound("Comment not found.");
        }

        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);
        if (existing.UserId != currentUser.Id && !isAdmin)
        {
            return SocialOperationResult<bool>.Forbidden("You can only delete your own comments.");
        }

        var deleted = await _commentStore.DeleteAsync(commentId, cancellationToken).ConfigureAwait(false);
        return deleted
            ? SocialOperationResult<bool>.Ok(true)
            : SocialOperationResult<bool>.NotFound("Comment not found.");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecentCommentDto>> GetRecentCommentsAsync(
        User currentUser,
        int limit,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableComments)
        {
            return [];
        }

        var clampedLimit = Math.Clamp(limit, 1, 100);
        var rawRecent = await _commentStore
            .GetRecentAsync(Math.Max(clampedLimit * 5, 100), cancellationToken)
            .ConfigureAwait(false);

        if (rawRecent.Count == 0)
        {
            return [];
        }

        var distinctItemIds = rawRecent.Select(c => c.ItemId).Distinct().ToArray();
        var itemQuery = new InternalItemsQuery(currentUser)
        {
            ItemIds = distinctItemIds,
            Recursive = true
        };

        if (includeItemTypes is { Count: > 0 })
        {
            itemQuery.IncludeItemTypes = includeItemTypes.ToArray();
        }

        var visibleItemsById = _libraryManager
            .GetItemList(itemQuery)
            .ToDictionary(i => i.Id, i => i);

        if (visibleItemsById.Count == 0)
        {
            return [];
        }

        var allUsers = _userManager.GetUsers().ToList();
        var userById = allUsers.ToDictionary(u => u.Id, u => u);
        var userDtoLookup = BuildUserDtoLookup(allUsers);
        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);

        var results = new List<RecentCommentDto>(clampedLimit);
        foreach (var record in rawRecent)
        {
            if (!visibleItemsById.TryGetValue(record.ItemId, out var item))
            {
                continue;
            }

            if (!IsCommentAuthorVisible(record.UserId, currentUser.Id, userById, config))
            {
                continue;
            }

            var authorDto = ResolveCommentAuthorDto(record.UserId, userDtoLookup);
            var commentDto = MapComment(record, authorDto, currentUser.Id, isAdmin);

            string? seriesName = null;
            Guid? seriesId = null;
            if (item is Episode episode)
            {
                seriesName = episode.SeriesName;
                seriesId = episode.SeriesId != Guid.Empty ? episode.SeriesId : null;
            }
            else if (item is Season season)
            {
                seriesName = season.SeriesName;
                seriesId = season.SeriesId != Guid.Empty ? season.SeriesId : null;
            }

            results.Add(new RecentCommentDto
            {
                Comment = commentDto,
                ItemName = item.Name ?? string.Empty,
                ItemType = item.GetBaseItemKind().ToString(),
                ProductionYear = item.ProductionYear,
                SeriesName = seriesName,
                SeriesId = seriesId
            });

            if (results.Count >= clampedLimit)
            {
                break;
            }
        }

        return results;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PopularItemDto>> GetPopularItemsAsync(
        User currentUser,
        int limit,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        bool includeSelf,
        CancellationToken cancellationToken)
    {
        var clampedLimit = Math.Clamp(limit, 1, 100);
        var config = _configProvider.Current;
        var allUsers = _userManager.GetUsers().ToList();
        var userDtoLookup = BuildUserDtoLookup(allUsers);
        var allPreferences = await _preferencesStore.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var itemTypesArray = includeItemTypes is { Count: > 0 } ? includeItemTypes.ToArray() : [];

        var includeAllTypes = itemTypesArray.Length == 0;
        var rollupSeriesFromEpisodes = includeAllTypes || itemTypesArray.Contains(BaseItemKind.Series);
        var rollupAlbumsFromAudio = itemTypesArray.Contains(BaseItemKind.MusicAlbum);
        var directPlayTypes = includeAllTypes
            ? []
            : itemTypesArray.Where(k => k != BaseItemKind.Series && k != BaseItemKind.MusicAlbum).ToArray();
        var queryDirectPlays = includeAllTypes || directPlayTypes.Length > 0;
        var episodesIncludedInDirect = includeAllTypes || directPlayTypes.Contains(BaseItemKind.Episode);
        var audioIncludedInDirect = includeAllTypes || directPlayTypes.Contains(BaseItemKind.Audio);

        var itemTrackers = new Dictionary<Guid, PopularItemTracker>();

        foreach (var candidate in GetEligibleReactionUsers(allUsers, currentUser, includeSelf, config))
        {
            var effective = ResolveEffectiveFlags(candidate.Id, allPreferences, config);

            if (effective.ShareFavorites)
            {
                var favQuery = new InternalItemsQuery(candidate)
                {
                    IsFavorite = true,
                    Recursive = true,
                    IncludeItemTypes = itemTypesArray
                };

                foreach (var favItem in _libraryManager.GetItemList(favQuery) ?? [])
                {
                    GetOrCreateTracker(itemTrackers, favItem.Id).FavoritedUserIds.Add(candidate.Id);
                }
            }

            if (effective.ShareLikes)
            {
                var likeQuery = new InternalItemsQuery(candidate)
                {
                    IsLiked = true,
                    Recursive = true,
                    IncludeItemTypes = itemTypesArray
                };

                foreach (var likedItem in _libraryManager.GetItemList(likeQuery) ?? [])
                {
                    GetOrCreateTracker(itemTrackers, likedItem.Id).LikedUserIds.Add(candidate.Id);
                }
            }

            if (queryDirectPlays)
            {
                CollectStreamedWatchTime(
                    candidate,
                    directPlayTypes,
                    itemTrackers,
                    addToItemSelf: true,
                    rollupEpisodesToSeries: rollupSeriesFromEpisodes && episodesIncludedInDirect,
                    rollupAudioToAlbum: rollupAlbumsFromAudio && audioIncludedInDirect);
            }

            if (rollupSeriesFromEpisodes && !episodesIncludedInDirect)
            {
                CollectStreamedWatchTime(
                    candidate,
                    [BaseItemKind.Episode],
                    itemTrackers,
                    addToItemSelf: false,
                    rollupEpisodesToSeries: true,
                    rollupAudioToAlbum: false);
            }

            if (rollupAlbumsFromAudio && !audioIncludedInDirect)
            {
                CollectStreamedWatchTime(
                    candidate,
                    [BaseItemKind.Audio],
                    itemTrackers,
                    addToItemSelf: false,
                    rollupEpisodesToSeries: false,
                    rollupAudioToAlbum: true);
            }
        }

        if (itemTrackers.Count == 0)
        {
            return [];
        }

        // Filter candidates strictly through Jellyfin's native visibility check for currentUser.
        var visibleItems = _libraryManager.GetItemList(new InternalItemsQuery(currentUser)
        {
            ItemIds = itemTrackers.Keys.ToArray(),
            Recursive = true,
            IncludeItemTypes = itemTypesArray
        }) ?? [];

        if (visibleItems.Count == 0)
        {
            return [];
        }

        var visibleIds = visibleItems.Select(i => i.Id).ToArray();
        IReadOnlyDictionary<Guid, IReadOnlyList<CommentRecord>> commentsByItem =
            config.EnableComments
                ? await _commentStore.GetByItemIdsAsync(visibleIds, cancellationToken).ConfigureAwait(false)
                : new Dictionary<Guid, IReadOnlyList<CommentRecord>>();

        var popular = new List<PopularItemDto>(visibleItems.Count);
        foreach (var item in visibleItems)
        {
            var tracker = itemTrackers[item.Id];
            var favoritedBy = new List<SocialUserDto>(tracker.FavoritedUserIds.Count);
            var likedBy = new List<SocialUserDto>(tracker.LikedUserIds.Count);
            var reactions = new List<UserReactionDto>();

            var allReactingUserIds = new HashSet<Guid>(tracker.FavoritedUserIds);
            allReactingUserIds.UnionWith(tracker.LikedUserIds);

            foreach (var userId in allReactingUserIds)
            {
                if (!userDtoLookup.TryGetValue(userId, out var userDto))
                {
                    continue;
                }

                var isFav = tracker.FavoritedUserIds.Contains(userId);
                var isLiked = tracker.LikedUserIds.Contains(userId);

                if (isFav)
                {
                    favoritedBy.Add(userDto);
                }

                if (isLiked)
                {
                    likedBy.Add(userDto);
                }

                reactions.Add(new UserReactionDto
                {
                    UserId = userDto.UserId,
                    UserName = userDto.UserName,
                    PrimaryImageTag = userDto.PrimaryImageTag,
                    IsFavorite = isFav,
                    Likes = isLiked ? true : null
                });
            }

            favoritedBy.Sort((a, b) => string.Compare(a.UserName, b.UserName, StringComparison.OrdinalIgnoreCase));
            likedBy.Sort((a, b) => string.Compare(a.UserName, b.UserName, StringComparison.OrdinalIgnoreCase));
            reactions.Sort((a, b) => string.Compare(a.UserName, b.UserName, StringComparison.OrdinalIgnoreCase));

            var visibleCommentCount = 0;
            if (config.EnableComments && commentsByItem.TryGetValue(item.Id, out var rawComments))
            {
                visibleCommentCount = MapVisibleComments(rawComments, currentUser, allUsers, userDtoLookup, config).Count;
            }

            var streamedSeconds = tracker.StreamedTicks / TimeSpan.TicksPerSecond;
            var streamedHours = Math.Round(tracker.StreamedTicks / (double)TimeSpan.TicksPerHour, 2);
            var popularityScore = CalculatePopularityScore(
                positiveUserCount: reactions.Count,
                favoriteCount: favoritedBy.Count,
                likeCount: likedBy.Count,
                commentCount: visibleCommentCount,
                streamedHours: streamedHours);

            popular.Add(new PopularItemDto
            {
                ItemId = item.Id,
                Name = item.Name ?? string.Empty,
                ItemType = item.GetBaseItemKind().ToString(),
                ProductionYear = item.ProductionYear,
                FavoritedBy = favoritedBy,
                LikedBy = likedBy,
                Reactions = reactions,
                Counts = new ItemSocialCountsDto
                {
                    FavoriteCount = favoritedBy.Count,
                    LikeCount = likedBy.Count,
                    DislikeCount = 0,
                    PositiveUserCount = reactions.Count,
                    CommentCount = visibleCommentCount
                },
                StreamedHours = streamedHours,
                StreamedSeconds = streamedSeconds,
                PlayCount = tracker.PlayCount,
                PopularityScore = popularityScore
            });
        }

        return popular
            .OrderByDescending(p => p.PopularityScore)
            .ThenByDescending(p => p.StreamedSeconds)
            .ThenByDescending(p => p.Counts.PositiveUserCount)
            .ThenByDescending(p => p.Counts.FavoriteCount)
            .ThenByDescending(p => p.Counts.LikeCount)
            .ThenByDescending(p => p.Counts.CommentCount)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Take(clampedLimit)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<UserSocialPreferencesDto> GetUserPreferencesAsync(
        User currentUser,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var stored = await _preferencesStore.GetAsync(currentUser.Id, cancellationToken).ConfigureAwait(false);
        return BuildPreferencesDto(stored, config);
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<UserSocialPreferencesDto>> UpdateUserPreferencesAsync(
        User currentUser,
        UpdateUserSocialPreferencesRequestDto request,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.AllowUserPrivacyOverrides)
        {
            return SocialOperationResult<UserSocialPreferencesDto>.Forbidden(
                "User privacy overrides are disabled by the server administrator.");
        }

        var record = new UserPreferencesRecord
        {
            ShareFavorites = request.ShareFavorites,
            ShareLikes = request.ShareLikes,
            ShareDislikes = request.ShareDislikes
        };

        await _preferencesStore.SetAsync(currentUser.Id, record, cancellationToken).ConfigureAwait(false);
        var effective = BuildPreferencesDto(record.IsEmpty ? null : record, config);
        return SocialOperationResult<UserSocialPreferencesDto>.Ok(effective);
    }

    private static IEnumerable<User> GetEligibleReactionUsers(
        IReadOnlyList<User> allUsers,
        User currentUser,
        bool includeSelf,
        PluginConfiguration config)
    {
        foreach (var user in allUsers.OrderBy(u => u.Username, StringComparer.OrdinalIgnoreCase))
        {
            if (user.HasPermission(PermissionKind.IsDisabled))
            {
                continue;
            }

            if (!includeSelf && user.Id == currentUser.Id)
            {
                continue;
            }

            if (config.ExcludeHiddenUsers && user.Id != currentUser.Id && user.HasPermission(PermissionKind.IsHidden))
            {
                continue;
            }

            yield return user;
        }
    }

    private static EffectiveSharingFlags ResolveEffectiveFlags(
        Guid userId,
        IReadOnlyDictionary<Guid, UserPreferencesRecord> allPreferences,
        PluginConfiguration config)
    {
        if (config.AllowUserPrivacyOverrides && allPreferences.TryGetValue(userId, out var pref))
        {
            return new EffectiveSharingFlags(
                pref.ShareFavorites ?? config.ShareFavoritesByDefault,
                pref.ShareLikes ?? config.ShareLikesByDefault,
                pref.ShareDislikes ?? config.ShareDislikesByDefault);
        }

        return new EffectiveSharingFlags(
            config.ShareFavoritesByDefault,
            config.ShareLikesByDefault,
            config.ShareDislikesByDefault);
    }

    private static void CollectUserReaction(
        User candidate,
        IReadOnlyDictionary<Guid, SocialUserDto> userDtoLookup,
        UserItemData userData,
        EffectiveSharingFlags effective,
        List<SocialUserDto> favoritedBy,
        List<SocialUserDto> likedBy,
        List<SocialUserDto> dislikedBy,
        List<UserReactionDto> reactions)
    {
        var isFav = effective.ShareFavorites && userData.IsFavorite;
        bool? sharedLikes = userData.Likes switch
        {
            true when effective.ShareLikes => true,
            false when effective.ShareDislikes => false,
            _ => null
        };

        if (!isFav && !sharedLikes.HasValue)
        {
            return;
        }

        var userDto = userDtoLookup[candidate.Id];
        if (isFav)
        {
            favoritedBy.Add(userDto);
        }

        if (sharedLikes == true)
        {
            likedBy.Add(userDto);
        }
        else if (sharedLikes == false)
        {
            dislikedBy.Add(userDto);
        }

        reactions.Add(new UserReactionDto
        {
            UserId = userDto.UserId,
            UserName = userDto.UserName,
            PrimaryImageTag = userDto.PrimaryImageTag,
            IsFavorite = isFav,
            Likes = sharedLikes
        });
    }

    private Dictionary<Guid, SocialUserDto> BuildUserDtoLookup(IReadOnlyList<User> users)
    {
        var lookup = new Dictionary<Guid, SocialUserDto>(users.Count);
        foreach (var user in users)
        {
            lookup[user.Id] = BuildSingleUserDto(user);
        }

        return lookup;
    }

    private SocialUserDto BuildSingleUserDto(User user)
    {
        var nativeDto = _userManager.GetUserDto(user, null);
        return new SocialUserDto
        {
            UserId = user.Id,
            UserName = user.Username,
            PrimaryImageTag = nativeDto?.PrimaryImageTag
        };
    }

    private static IReadOnlyList<ItemCommentDto> MapVisibleComments(
        IReadOnlyList<CommentRecord> rawComments,
        User currentUser,
        IReadOnlyList<User> allUsers,
        IReadOnlyDictionary<Guid, SocialUserDto> userDtoLookup,
        PluginConfiguration config)
    {
        if (rawComments.Count == 0)
        {
            return [];
        }

        var userById = allUsers.ToDictionary(u => u.Id, u => u);
        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);
        var result = new List<ItemCommentDto>(rawComments.Count);

        foreach (var record in rawComments)
        {
            if (!IsCommentAuthorVisible(record.UserId, currentUser.Id, userById, config))
            {
                continue;
            }

            var authorDto = ResolveCommentAuthorDto(record.UserId, userDtoLookup);
            result.Add(MapComment(record, authorDto, currentUser.Id, isAdmin));
        }

        return result;
    }

    private static bool IsCommentAuthorVisible(
        Guid authorId,
        Guid currentUserId,
        IReadOnlyDictionary<Guid, User> userById,
        PluginConfiguration config)
    {
        if (authorId == currentUserId)
        {
            return true;
        }

        if (!userById.TryGetValue(authorId, out var author))
        {
            // Keep historical comments from deleted users visible with a fallback label.
            return true;
        }

        if (author.HasPermission(PermissionKind.IsDisabled))
        {
            return false;
        }

        if (config.ExcludeHiddenUsers && author.HasPermission(PermissionKind.IsHidden))
        {
            return false;
        }

        return true;
    }

    private static SocialUserDto ResolveCommentAuthorDto(
        Guid authorId,
        IReadOnlyDictionary<Guid, SocialUserDto> userDtoLookup)
    {
        if (userDtoLookup.TryGetValue(authorId, out var dto))
        {
            return dto;
        }

        return new SocialUserDto
        {
            UserId = authorId,
            UserName = "Deleted User",
            PrimaryImageTag = null
        };
    }

    private static ItemCommentDto MapComment(
        CommentRecord record,
        SocialUserDto author,
        Guid currentUserId,
        bool currentUserIsAdmin)
    {
        var isOwn = record.UserId == currentUserId;
        return new ItemCommentDto
        {
            Id = record.Id,
            ItemId = record.ItemId,
            UserId = record.UserId,
            UserName = author.UserName,
            PrimaryImageTag = author.PrimaryImageTag,
            Text = record.Text,
            IsSpoiler = record.IsSpoiler,
            CreatedAtUtc = record.CreatedAtUtc,
            UpdatedAtUtc = record.UpdatedAtUtc,
            IsOwnComment = isOwn,
            CanEdit = isOwn,
            CanDelete = isOwn || currentUserIsAdmin
        };
    }

    private static string? ValidateCommentText(string? text, PluginConfiguration config, out string normalized)
    {
        normalized = (text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return "Comment text must not be empty.";
        }

        var maxLength = config.GetEffectiveMaxCommentLength();
        if (normalized.Length > maxLength)
        {
            return $"Comment text must not exceed {maxLength} characters.";
        }

        return null;
    }

    private static UserSocialPreferencesDto BuildPreferencesDto(UserPreferencesRecord? stored, PluginConfiguration config)
    {
        var applyOverrides = config.AllowUserPrivacyOverrides && stored is not null && !stored.IsEmpty;
        return new UserSocialPreferencesDto
        {
            ShareFavorites = applyOverrides ? (stored!.ShareFavorites ?? config.ShareFavoritesByDefault) : config.ShareFavoritesByDefault,
            ShareLikes = applyOverrides ? (stored!.ShareLikes ?? config.ShareLikesByDefault) : config.ShareLikesByDefault,
            ShareDislikes = applyOverrides ? (stored!.ShareDislikes ?? config.ShareDislikesByDefault) : config.ShareDislikesByDefault,
            CanOverride = config.AllowUserPrivacyOverrides,
            UsingServerDefaults = !applyOverrides
        };
    }

    private readonly record struct EffectiveSharingFlags(bool ShareFavorites, bool ShareLikes, bool ShareDislikes)
    {
        public bool ShareAny => ShareFavorites || ShareLikes || ShareDislikes;
    }

    private sealed class ItemAccumulator(Guid itemId)
    {
        public Guid ItemId { get; } = itemId;

        public List<SocialUserDto> FavoritedBy { get; } = [];

        public List<SocialUserDto> LikedBy { get; } = [];

        public List<SocialUserDto> DislikedBy { get; } = [];

        public List<UserReactionDto> Reactions { get; } = [];
    }

    private void CollectStreamedWatchTime(
        User candidate,
        BaseItemKind[] includeItemTypes,
        Dictionary<Guid, PopularItemTracker> itemTrackers,
        bool addToItemSelf,
        bool rollupEpisodesToSeries,
        bool rollupAudioToAlbum)
    {
        var watchedById = new Dictionary<Guid, BaseItem>();

        var playedItems = _libraryManager.GetItemList(new InternalItemsQuery(candidate)
        {
            IsPlayed = true,
            Recursive = true,
            IncludeItemTypes = includeItemTypes
        }) ?? [];

        foreach (var item in playedItems)
        {
            watchedById[item.Id] = item;
        }

        var resumableItems = _libraryManager.GetItemList(new InternalItemsQuery(candidate)
        {
            IsResumable = true,
            Recursive = true,
            IncludeItemTypes = includeItemTypes
        }) ?? [];

        foreach (var item in resumableItems)
        {
            watchedById[item.Id] = item;
        }

        if (watchedById.Count == 0)
        {
            return;
        }

        var watchedList = watchedById.Values.ToList();
        var batchData = _userDataManager.GetUserDataBatch(watchedList, candidate);

        foreach (var item in watchedList)
        {
            UserItemData? userData = null;
            if (batchData is null || !batchData.TryGetValue(item.Id, out userData))
            {
                userData = _userDataManager.GetUserData(candidate, item);
            }

            if (userData is null)
            {
                continue;
            }

            var (streamedTicks, completedPlays) = CalculateUserStreamedTicks(item, userData);
            if (streamedTicks <= 0 && completedPlays <= 0)
            {
                continue;
            }

            if (addToItemSelf)
            {
                var tracker = GetOrCreateTracker(itemTrackers, item.Id);
                tracker.StreamedTicks += streamedTicks;
                tracker.PlayCount += completedPlays;
            }

            if (rollupEpisodesToSeries && item is Episode episode && episode.SeriesId != Guid.Empty)
            {
                var seriesTracker = GetOrCreateTracker(itemTrackers, episode.SeriesId);
                seriesTracker.StreamedTicks += streamedTicks;
                seriesTracker.PlayCount += completedPlays;
            }

            if (rollupAudioToAlbum && item.GetBaseItemKind() == BaseItemKind.Audio && item.ParentId != Guid.Empty)
            {
                var albumTracker = GetOrCreateTracker(itemTrackers, item.ParentId);
                albumTracker.StreamedTicks += streamedTicks;
                albumTracker.PlayCount += completedPlays;
            }
        }
    }

    private static (long StreamedTicks, int CompletedPlays) CalculateUserStreamedTicks(
        BaseItem item,
        UserItemData userData)
    {
        var runtimeTicks = Math.Max(0L, item.RunTimeTicks ?? 0L);
        var completedPlays = Math.Max(0, userData.PlayCount);
        if (completedPlays == 0 && userData.Played)
        {
            completedPlays = 1;
        }

        var partialTicks = Math.Max(0L, userData.PlaybackPositionTicks);
        if (runtimeTicks > 0 && partialTicks > runtimeTicks)
        {
            partialTicks = runtimeTicks;
        }

        var completedTicks = runtimeTicks > 0 && completedPlays > 0
            ? (long)completedPlays * runtimeTicks
            : 0L;

        return (completedTicks + partialTicks, completedPlays);
    }

    internal static double CalculatePopularityScore(
        int positiveUserCount,
        int favoriteCount,
        int likeCount,
        int commentCount,
        double streamedHours)
    {
        var reactionScore = (positiveUserCount * 4.0)
            + (favoriteCount * 1.5)
            + (likeCount * 0.5)
            + (commentCount > 0 ? 0.5 * Math.Log2(1.0 + commentCount) : 0.0);

        var watchScore = streamedHours > 0
            ? 3.0 * Math.Log2(1.0 + streamedHours)
            : 0.0;

        return Math.Round(reactionScore + watchScore, 4);
    }

    private static PopularItemTracker GetOrCreateTracker(
        Dictionary<Guid, PopularItemTracker> trackers,
        Guid itemId)
    {
        if (!trackers.TryGetValue(itemId, out var tracker))
        {
            tracker = new PopularItemTracker(itemId);
            trackers[itemId] = tracker;
        }

        return tracker;
    }

    private sealed class PopularItemTracker(Guid itemId)
    {
        public Guid ItemId { get; } = itemId;

        public HashSet<Guid> FavoritedUserIds { get; } = [];

        public HashSet<Guid> LikedUserIds { get; } = [];

        public long StreamedTicks { get; set; }

        public int PlayCount { get; set; }
    }
}
