using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiSocial.Services;

/// <summary>Aggregates shared native favorites, likes, dislikes, batch summaries, and popularity ranking.</summary>
public interface IReactionService
{
    /// <summary>Gets complete social reactions + comments for a single item.</summary>
    Task<SocialOperationResult<ItemSocialResponseDto>> GetItemSocialAsync(
        User currentUser, Guid itemId, bool includeSelf, bool newestCommentsFirst, CancellationToken ct);

    /// <summary>Batch-queries reactions and counts for multiple items using Jellyfin's native batch API.</summary>
    Task<SocialOperationResult<BatchSocialResponseDto>> GetItemsBatchAsync(
        User currentUser, BatchSocialRequestDto request, CancellationToken ct);

    /// <summary>Ranks popular items across server users combining favorites, likes, and estimated streamed hours.</summary>
    Task<IReadOnlyList<PopularItemDto>> GetPopularAsync(
        User currentUser, int limit, IReadOnlyList<BaseItemKind>? includeItemTypes, bool includeSelf, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IReactionService"/>.</summary>
public sealed class ReactionService : IReactionService
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly ICommentStore _commentStore;
    private readonly IMomentStore _momentStore;
    private readonly ISocialPreferencesStore _prefsStore;
    private readonly ISocialConfigurationProvider _config;

    /// <summary>Initializes a new instance of <see cref="ReactionService"/>.</summary>
    public ReactionService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        ICommentStore commentStore,
        IMomentStore momentStore,
        ISocialPreferencesStore prefsStore,
        ISocialConfigurationProvider config)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _commentStore = commentStore;
        _momentStore = momentStore;
        _prefsStore = prefsStore;
        _config = config;
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<ItemSocialResponseDto>> GetItemSocialAsync(
        User currentUser, Guid itemId, bool includeSelf, bool newestCommentsFirst, CancellationToken ct)
    {
        var item = _libraryManager.GetItemById<BaseItem>(itemId, currentUser);
        if (item is null)
        {
            return SocialOperationResult<ItemSocialResponseDto>.NotFound("Item not found.");
        }

        var cfg = _config.Current;
        var allUsers = _userManager.GetUsers().ToList();
        var userMap = allUsers.ToDictionary(u => u.Id, u => SocialHelper.ToUserDto(u, u.Id));
        var prefs = await _prefsStore.GetAllAsync(ct).ConfigureAwait(false);

        var acc = new ItemAcc();
        foreach (var candidate in SocialHelper.GetEligibleUsers(allUsers, currentUser, includeSelf, cfg))
        {
            var flags = SocialHelper.ResolveShareFlags(candidate.Id, prefs, cfg);
            if (!flags.ShareAny) continue;
            var ud = _userDataManager.GetUserData(candidate, item);
            if (ud is not null) Collect(userMap[candidate.Id], ud, flags, acc);
        }

        IReadOnlyList<ItemCommentDto> comments = [];
        if (cfg.EnableComments)
        {
            var raw = await _commentStore.GetByItemIdAsync(item.Id, newestCommentsFirst, ct).ConfigureAwait(false);
            comments = raw.Select(r => MapComment(r, currentUser, userMap)).ToList();
        }

        var momentCounts = cfg.EnableMoments
            ? await _momentStore.GetMomentCountsAsync([item.Id], currentUser.Id, ct).ConfigureAwait(false)
            : new Dictionary<Guid, int>();

        return SocialOperationResult<ItemSocialResponseDto>.Ok(new ItemSocialResponseDto
        {
            ItemId = item.Id,
            FavoritedBy = acc.Favs,
            LikedBy = acc.Likes,
            DislikedBy = acc.Dislikes,
            Reactions = acc.Reactions,
            Comments = comments,
            Counts = new ItemSocialCountsDto
            {
                FavoriteCount = acc.Favs.Count,
                LikeCount = acc.Likes.Count,
                DislikeCount = acc.Dislikes.Count,
                PositiveUserCount = acc.Reactions.Count(r => r.IsFavorite || r.Likes == true),
                CommentCount = comments.Count,
                MomentCount = momentCounts.GetValueOrDefault(item.Id, 0)
            }
        });
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<BatchSocialResponseDto>> GetItemsBatchAsync(
        User currentUser, BatchSocialRequestDto request, CancellationToken ct)
    {
        var cfg = _config.Current;
        var maxBatch = cfg.GetEffectiveMaxBatchSize();
        var ids = (request.ItemIds ?? []).Where(id => id != Guid.Empty).Distinct().ToArray();
        if (ids.Length > maxBatch)
        {
            return SocialOperationResult<BatchSocialResponseDto>.BadRequest($"Maximum {maxBatch} IDs allowed per batch.");
        }

        if (ids.Length == 0)
        {
            return SocialOperationResult<BatchSocialResponseDto>.Ok(new BatchSocialResponseDto());
        }

        var items = _libraryManager.GetItemList(new InternalItemsQuery(currentUser) { ItemIds = ids, Recursive = true });
        if (items.Count == 0)
        {
            return SocialOperationResult<BatchSocialResponseDto>.Ok(new BatchSocialResponseDto());
        }

        var allUsers = _userManager.GetUsers().ToList();
        var userMap = allUsers.ToDictionary(u => u.Id, u => SocialHelper.ToUserDto(u, u.Id));
        var prefs = await _prefsStore.GetAllAsync(ct).ConfigureAwait(false);
        var accs = items.ToDictionary(i => i.Id, _ => new ItemAcc());

        foreach (var candidate in SocialHelper.GetEligibleUsers(allUsers, currentUser, request.IncludeSelf, cfg))
        {
            var flags = SocialHelper.ResolveShareFlags(candidate.Id, prefs, cfg);
            if (!flags.ShareAny) continue;
            var batch = _userDataManager.GetUserDataBatch(items, candidate);
            if (batch is null) continue;
            foreach (var item in items)
            {
                if (batch.TryGetValue(item.Id, out var ud) && ud is not null)
                {
                    Collect(userMap[candidate.Id], ud, flags, accs[item.Id]);
                }
            }
        }

        var itemIds = items.Select(i => i.Id).ToArray();
        var commentsByItem = cfg.EnableComments
            ? await _commentStore.GetByItemIdsAsync(itemIds, ct).ConfigureAwait(false)
            : new Dictionary<Guid, IReadOnlyList<CommentRecord>>();
        var momentCounts = cfg.EnableMoments
            ? await _momentStore.GetMomentCountsAsync(itemIds, currentUser.Id, ct).ConfigureAwait(false)
            : new Dictionary<Guid, int>();

        var summaries = items.Select(item =>
        {
            var acc = accs[item.Id];
            var rawComments = commentsByItem.GetValueOrDefault(item.Id, []);
            var mapped = request.IncludeComments
                ? rawComments.Select(r => MapComment(r, currentUser, userMap)).ToList()
                : null;
            return new ItemSocialSummaryDto
            {
                ItemId = item.Id,
                FavoritedBy = acc.Favs,
                LikedBy = acc.Likes,
                DislikedBy = acc.Dislikes,
                Reactions = acc.Reactions,
                Comments = mapped,
                Counts = new ItemSocialCountsDto
                {
                    FavoriteCount = acc.Favs.Count,
                    LikeCount = acc.Likes.Count,
                    DislikeCount = acc.Dislikes.Count,
                    PositiveUserCount = acc.Reactions.Count(r => r.IsFavorite || r.Likes == true),
                    CommentCount = rawComments.Count,
                    MomentCount = momentCounts.GetValueOrDefault(item.Id, 0)
                }
            };
        }).ToList();

        return SocialOperationResult<BatchSocialResponseDto>.Ok(new BatchSocialResponseDto
        {
            Items = summaries,
            TotalRecordCount = summaries.Count
        });
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PopularItemDto>> GetPopularAsync(
        User currentUser, int limit, IReadOnlyList<BaseItemKind>? includeItemTypes, bool includeSelf, CancellationToken ct)
    {
        var cfg = _config.Current;
        var kinds = includeItemTypes is { Count: > 0 } ? includeItemTypes.ToArray() : [BaseItemKind.Movie, BaseItemKind.Series];
        var items = _libraryManager.GetItemList(new InternalItemsQuery(currentUser)
        {
            IncludeItemTypes = kinds,
            Recursive = true,
            Limit = 250
        });
        if (items.Count == 0) return [];

        var allUsers = _userManager.GetUsers().ToList();
        var userMap = allUsers.ToDictionary(u => u.Id, u => SocialHelper.ToUserDto(u, u.Id));
        var prefs = await _prefsStore.GetAllAsync(ct).ConfigureAwait(false);
        var accs = items.ToDictionary(i => i.Id, _ => new ItemAcc());
        var secondsMap = items.ToDictionary(i => i.Id, _ => 0L);
        var playsMap = items.ToDictionary(i => i.Id, _ => 0);

        foreach (var candidate in SocialHelper.GetEligibleUsers(allUsers, currentUser, includeSelf, cfg))
        {
            var flags = SocialHelper.ResolveShareFlags(candidate.Id, prefs, cfg);
            var batch = _userDataManager.GetUserDataBatch(items, candidate);
            if (batch is null) continue;
            foreach (var item in items)
            {
                if (!batch.TryGetValue(item.Id, out var ud) || ud is null) continue;
                if (flags.ShareAny) Collect(userMap[candidate.Id], ud, flags, accs[item.Id]);
                if (ud.PlayCount > 0)
                {
                    playsMap[item.Id] += ud.PlayCount;
                    var runtimeSec = item.RunTimeTicks is > 0 ? item.RunTimeTicks.Value / TimeSpan.TicksPerSecond : 5400L;
                    secondsMap[item.Id] += runtimeSec * ud.PlayCount;
                }
            }
        }

        var ranked = new List<PopularItemDto>();
        foreach (var item in items)
        {
            var acc = accs[item.Id];
            var sec = secondsMap[item.Id];
            var plays = playsMap[item.Id];
            var hours = Math.Round(sec / 3600.0, 1);
            var score = (acc.Favs.Count * 3.0) + (acc.Likes.Count * 2.0) + Math.Min(10.0, hours * 0.5) - (acc.Dislikes.Count * 1.5);
            if (score <= 0 && plays == 0) continue;

            ranked.Add(new PopularItemDto
            {
                ItemId = item.Id,
                Name = item.Name ?? string.Empty,
                ItemType = item.GetBaseItemKind().ToString(),
                ProductionYear = item.ProductionYear,
                FavoritedBy = acc.Favs,
                LikedBy = acc.Likes,
                Reactions = acc.Reactions,
                Counts = new ItemSocialCountsDto
                {
                    FavoriteCount = acc.Favs.Count,
                    LikeCount = acc.Likes.Count,
                    DislikeCount = acc.Dislikes.Count,
                    PositiveUserCount = acc.Reactions.Count(r => r.IsFavorite || r.Likes == true)
                },
                StreamedHours = hours,
                StreamedSeconds = sec,
                PlayCount = plays,
                PopularityScore = Math.Round(score, 2)
            });
        }

        return ranked
            .OrderByDescending(p => p.PopularityScore)
            .ThenByDescending(p => p.StreamedSeconds)
            .Take(Math.Clamp(limit, 1, 100))
            .ToList();
    }

    private static void Collect(SocialUserDto user, UserItemData ud, SocialHelper.EffectiveShareFlags flags, ItemAcc acc)
    {
        var fav = flags.Favorites && ud.IsFavorite;
        bool? like = ud.Likes switch
        {
            true when flags.Likes => true,
            false when flags.Dislikes => false,
            _ => null
        };
        if (!fav && !like.HasValue) return;
        if (fav) acc.Favs.Add(user);
        if (like == true) acc.Likes.Add(user);
        else if (like == false) acc.Dislikes.Add(user);
        acc.Reactions.Add(new UserReactionDto
        {
            UserId = user.UserId,
            UserName = user.UserName,
            PrimaryImageTag = user.PrimaryImageTag,
            IsFavorite = fav,
            Likes = like
        });
    }

    private static ItemCommentDto MapComment(CommentRecord r, User viewer, IReadOnlyDictionary<Guid, SocialUserDto> users)
    {
        users.TryGetValue(r.UserId, out var u);
        var isOwn = r.UserId == viewer.Id;
        return new ItemCommentDto
        {
            Id = r.Id,
            ItemId = r.ItemId,
            UserId = r.UserId,
            UserName = u?.UserName ?? "Unbekannt",
            PrimaryImageTag = u?.PrimaryImageTag,
            Text = r.Text,
            IsSpoiler = r.IsSpoiler,
            CreatedAtUtc = r.CreatedAtUtc,
            UpdatedAtUtc = r.UpdatedAtUtc,
            IsOwnComment = isOwn,
            CanEdit = isOwn,
            CanDelete = isOwn || SocialHelper.IsAdmin(viewer)
        };
    }

    private sealed class ItemAcc
    {
        public List<SocialUserDto> Favs { get; } = [];
        public List<SocialUserDto> Likes { get; } = [];
        public List<SocialUserDto> Dislikes { get; } = [];
        public List<UserReactionDto> Reactions { get; } = [];
    }
}
