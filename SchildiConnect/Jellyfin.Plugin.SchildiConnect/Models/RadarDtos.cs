namespace Jellyfin.Plugin.SchildiConnect.Models;

/// <summary>User subscription for release radar alerts (ID-first for Jellyfin 12.4/13 stability).</summary>
public sealed class RadarSubscriptionDto
{
    /// <summary>Gets or sets subscription ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets target kind (Series, Person, Artist, Author, Genre).</summary>
    public string Kind { get; set; } = "Series";

    /// <summary>Gets or sets Jellyfin target entity ID (required for Series/Person/Artist/Author).</summary>
    public Guid? TargetId { get; set; }

    /// <summary>Gets or sets target display label (also used for Genre matching).</summary>
    public string TargetName { get; set; } = string.Empty;

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>Payload for <c>POST /SchildiConnect/Radar/Subscriptions</c>.</summary>
public sealed class CreateRadarSubscriptionRequest
{
    /// <summary>Gets or sets target kind (Series, Person, Artist, Author, Genre).</summary>
    public string Kind { get; set; } = "Series";

    /// <summary>Gets or sets Jellyfin target entity ID.</summary>
    public Guid? TargetId { get; set; }

    /// <summary>Gets or sets display name (required for Genre; auto-resolved for IDs when omitted).</summary>
    public string? TargetName { get; set; }
}

/// <summary>Bundled release radar notification entry for a user.</summary>
public sealed class RadarFeedItemDto
{
    /// <summary>Gets or sets event ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets primary target item ID to open in Schildi.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets primary item summary.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets summary headline (e.g. "Dark · Staffel 2 (8 Folgen neu)").</summary>
    public string Headline { get; set; } = string.Empty;

    /// <summary>Gets or sets matching reason (e.g. "Abonnierte Serie", "Folgt Christopher Nolan").</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Gets or sets how many newly added items were bundled into this entry.</summary>
    public int BundledCount { get; set; } = 1;

    /// <summary>Gets or sets the titles of this entry the user may lock under one code; empty for everybody else (since 2.5).</summary>
    public IReadOnlyList<Guid> LockableItemIds { get; set; } = [];

    /// <summary>Gets or sets creation/update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>Gets or sets whether this entry has been read.</summary>
    public bool IsRead { get; set; }
}

/// <summary>Paginated release radar feed response.</summary>
public sealed class RadarFeedResponseDto
{
    /// <summary>Gets or sets feed entries.</summary>
    public IReadOnlyList<RadarFeedItemDto> Items { get; set; } = [];

    /// <summary>Gets or sets total matching entries.</summary>
    public int TotalRecordCount { get; set; }

    /// <summary>Gets or sets unread count.</summary>
    public int UnreadCount { get; set; }
}
