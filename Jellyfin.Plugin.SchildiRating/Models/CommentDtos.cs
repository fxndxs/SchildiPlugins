using System.ComponentModel.DataAnnotations;

namespace Jellyfin.Plugin.SchildiRating.Models;

/// <summary>
/// A user-written comment on a Jellyfin item.
/// </summary>
public sealed class ItemCommentDto
{
    /// <summary>
    /// Gets or sets the unique comment ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin item ID the comment belongs to.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the author's Jellyfin user ID.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the author's display username.
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the author's Jellyfin profile image tag, if present.
    /// </summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>
    /// Gets or sets the comment text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the comment contains spoilers.
    /// </summary>
    public bool IsSpoiler { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the comment was created.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the comment was last edited, if ever.
    /// </summary>
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the requesting user authored this comment.
    /// </summary>
    public bool IsOwnComment { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the requesting user is permitted to edit this comment.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the requesting user is permitted to delete this comment.
    /// </summary>
    public bool CanDelete { get; set; }
}

/// <summary>
/// A recent comment enriched with lightweight Jellyfin item metadata for activity feeds.
/// </summary>
public sealed class RecentCommentDto
{
    /// <summary>
    /// Gets or sets the comment details.
    /// </summary>
    public ItemCommentDto Comment { get; set; } = new();

    /// <summary>
    /// Gets or sets the item display name.
    /// </summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin <c>BaseItemKind</c> string.
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the production year of the item, if available.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets the parent series name when the item is an episode or season.
    /// </summary>
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets the parent series ID when the item is an episode or season.
    /// </summary>
    public Guid? SeriesId { get; set; }
}

/// <summary>
/// Request payload for creating a new comment on an item.
/// </summary>
public sealed class CreateCommentRequestDto
{
    /// <summary>
    /// Gets or sets the comment body text.
    /// </summary>
    [Required]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the comment contains spoilers.
    /// </summary>
    public bool IsSpoiler { get; set; } = false;
}

/// <summary>
/// Request payload for updating an existing comment.
/// </summary>
public sealed class UpdateCommentRequestDto
{
    /// <summary>
    /// Gets or sets the updated comment body text.
    /// </summary>
    [Required]
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the comment contains spoilers.
    /// </summary>
    public bool IsSpoiler { get; set; } = false;
}
