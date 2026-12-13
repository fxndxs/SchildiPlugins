namespace Jellyfin.Plugin.SchildiSocial.Models;

/// <summary>User comment attached to a media item.</summary>
public sealed class ItemCommentDto
{
    /// <summary>Gets or sets comment ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets author user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets author username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets optional author image tag.</summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>Gets or sets comment text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets whether text contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets last edit timestamp.</summary>
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    /// <summary>Gets or sets whether caller authored this comment.</summary>
    public bool IsOwnComment { get; set; }

    /// <summary>Gets or sets whether caller may edit.</summary>
    public bool CanEdit { get; set; }

    /// <summary>Gets or sets whether caller may delete.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>Comment entry enriched with item context for <c>GET /SchildiSocial/Comments/Recent</c>.</summary>
public sealed class RecentCommentDto
{
    /// <summary>Gets or sets the comment.</summary>
    public ItemCommentDto Comment { get; set; } = new();

    /// <summary>Gets or sets item name.</summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>Gets or sets item type.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets optional year.</summary>
    public int? ProductionYear { get; set; }

    /// <summary>Gets or sets optional series name.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets optional series ID.</summary>
    public Guid? SeriesId { get; set; }
}

/// <summary>Payload for creating or editing a comment.</summary>
public sealed class SaveCommentRequest
{
    /// <summary>Gets or sets comment text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets whether text contains spoilers.</summary>
    public bool IsSpoiler { get; set; }
}
