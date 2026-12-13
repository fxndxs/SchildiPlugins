using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiSocial.Services;

/// <summary>Manages spoiler-protected user comments and recent comment feeds.</summary>
public interface ICommentService
{
    /// <summary>Gets recent comments visible to the caller.</summary>
    Task<IReadOnlyList<RecentCommentDto>> GetRecentCommentsAsync(
        User currentUser, int limit, IReadOnlyList<BaseItemKind>? includeItemTypes, CancellationToken ct);

    /// <summary>Creates a new comment on an accessible item.</summary>
    Task<SocialOperationResult<ItemCommentDto>> CreateCommentAsync(User user, Guid itemId, SaveCommentRequest request, CancellationToken ct);

    /// <summary>Edits an existing comment owned by the caller.</summary>
    Task<SocialOperationResult<ItemCommentDto>> UpdateCommentAsync(User user, Guid commentId, SaveCommentRequest request, CancellationToken ct);

    /// <summary>Deletes a comment owned by the caller (or any comment as admin).</summary>
    Task<SocialOperationResult<bool>> DeleteCommentAsync(User user, Guid commentId, CancellationToken ct);
}

/// <summary>Implementation of <see cref="ICommentService"/>.</summary>
public sealed class CommentService : ICommentService
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly ICommentStore _store;
    private readonly ISocialConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="CommentService"/>.</summary>
    public CommentService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        ICommentStore store,
        ISocialConfigurationProvider config)
        : this(userManager, libraryManager, store, config, TimeProvider.System)
    {
    }

    internal CommentService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        ICommentStore store,
        ISocialConfigurationProvider config,
        TimeProvider time)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _store = store;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RecentCommentDto>> GetRecentCommentsAsync(
        User currentUser, int limit, IReadOnlyList<BaseItemKind>? includeItemTypes, CancellationToken ct)
    {
        if (!_config.Current.EnableComments) return [];
        var raw = await _store.GetRecentAsync(Math.Clamp(limit, 1, 100) * 2, ct).ConfigureAwait(false);
        var allowedKinds = includeItemTypes is { Count: > 0 } ? includeItemTypes.ToHashSet() : null;
        var result = new List<RecentCommentDto>();

        foreach (var r in raw)
        {
            var item = _libraryManager.GetItemById<BaseItem>(r.ItemId, currentUser);
            if (item is null) continue;
            var kind = item.GetBaseItemKind();
            if (allowedKinds is not null && !allowedKinds.Contains(kind)) continue;

            var ep = item as Episode;
            result.Add(new RecentCommentDto
            {
                Comment = Map(r, currentUser),
                ItemName = item.Name ?? string.Empty,
                ItemType = kind.ToString(),
                ProductionYear = item.ProductionYear,
                SeriesName = ep?.SeriesName,
                SeriesId = ep is not null && ep.SeriesId != Guid.Empty ? ep.SeriesId : null
            });

            if (result.Count >= limit) break;
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<ItemCommentDto>> CreateCommentAsync(User user, Guid itemId, SaveCommentRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableComments) return SocialOperationResult<ItemCommentDto>.Forbidden("Comments are disabled.");
        if (_libraryManager.GetItemById<BaseItem>(itemId, user) is null)
            return SocialOperationResult<ItemCommentDto>.NotFound("Item not found.");

        var text = SocialHelper.NormalizeText(request.Text, cfg.GetEffectiveMaxCommentLength());
        if (string.IsNullOrEmpty(text))
            return SocialOperationResult<ItemCommentDto>.BadRequest("Comment text is required.");

        var record = new CommentRecord
        {
            Id = Guid.NewGuid(),
            ItemId = itemId,
            UserId = user.Id,
            Text = text,
            IsSpoiler = request.IsSpoiler,
            CreatedAtUtc = _time.GetUtcNow()
        };

        await _store.AddAsync(record, ct).ConfigureAwait(false);
        return SocialOperationResult<ItemCommentDto>.Ok(Map(record, user));
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<ItemCommentDto>> UpdateCommentAsync(User user, Guid commentId, SaveCommentRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableComments) return SocialOperationResult<ItemCommentDto>.Forbidden("Comments are disabled.");
        var text = SocialHelper.NormalizeText(request.Text, cfg.GetEffectiveMaxCommentLength());
        if (string.IsNullOrEmpty(text))
            return SocialOperationResult<ItemCommentDto>.BadRequest("Comment text is required.");

        var updated = await _store.UpdateAsync(commentId, user.Id, text, request.IsSpoiler, _time.GetUtcNow(), ct).ConfigureAwait(false);
        return updated is null
            ? SocialOperationResult<ItemCommentDto>.NotFound("Comment not found or not editable.")
            : SocialOperationResult<ItemCommentDto>.Ok(Map(updated, user));
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<bool>> DeleteCommentAsync(User user, Guid commentId, CancellationToken ct)
    {
        var deleted = await _store.DeleteAsync(commentId, user.Id, SocialHelper.IsAdmin(user), ct).ConfigureAwait(false);
        return deleted
            ? SocialOperationResult<bool>.Ok(true)
            : SocialOperationResult<bool>.NotFound("Comment not found.");
    }

    private ItemCommentDto Map(CommentRecord r, User viewer)
    {
        var author = SocialHelper.ToUserDto(_userManager.GetUserById(r.UserId), r.UserId);
        var isOwn = r.UserId == viewer.Id;
        return new ItemCommentDto
        {
            Id = r.Id,
            ItemId = r.ItemId,
            UserId = r.UserId,
            UserName = author.UserName,
            PrimaryImageTag = author.PrimaryImageTag,
            Text = r.Text,
            IsSpoiler = r.IsSpoiler,
            CreatedAtUtc = r.CreatedAtUtc,
            UpdatedAtUtc = r.UpdatedAtUtc,
            IsOwnComment = isOwn,
            CanEdit = isOwn,
            CanDelete = isOwn || SocialHelper.IsAdmin(viewer)
        };
    }
}
