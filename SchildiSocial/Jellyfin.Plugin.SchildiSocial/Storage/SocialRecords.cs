namespace Jellyfin.Plugin.SchildiSocial.Storage;

/// <summary>Persisted comment record.</summary>
public sealed class CommentRecord
{
    /// <summary>Gets or sets comment ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets author user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets text.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Gets or sets spoiler flag.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets edit timestamp.</summary>
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

/// <summary>Persisted user sharing preference overrides.</summary>
public sealed class UserSocialPreferencesRecord
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets favorite-sharing override.</summary>
    public bool? ShareFavorites { get; set; }

    /// <summary>Gets or sets like-sharing override.</summary>
    public bool? ShareLikes { get; set; }

    /// <summary>Gets or sets dislike-sharing override.</summary>
    public bool? ShareDislikes { get; set; }
}

/// <summary>Persisted scene moment record.</summary>
public sealed class SceneMomentRecord
{
    /// <summary>Gets or sets moment ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets author user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets optional note.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets start ticks.</summary>
    public long StartPositionTicks { get; set; }

    /// <summary>Gets or sets optional end ticks.</summary>
    public long? EndPositionTicks { get; set; }

    /// <summary>Gets or sets category.</summary>
    public string Category { get; set; } = "FavoriteScene";

    /// <summary>Gets or sets spoiler flag.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets shared visibility flag.</summary>
    public bool IsShared { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>Persisted chapter label overlay record.</summary>
public sealed class ItemChapterLabelsRecord
{
    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets map of chapter index -> custom label.</summary>
    public Dictionary<int, string> Labels { get; set; } = [];
}

/// <summary>Persisted book-club quote record.</summary>
public sealed class BookQuoteRecord
{
    /// <summary>Gets or sets quote ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets book item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets author user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets quoted passage text.</summary>
    public string QuoteText { get; set; } = string.Empty;

    /// <summary>Gets or sets optional commentary.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets optional location label.</summary>
    public string? LocationLabel { get; set; }

    /// <summary>Gets or sets spoiler flag.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
}
