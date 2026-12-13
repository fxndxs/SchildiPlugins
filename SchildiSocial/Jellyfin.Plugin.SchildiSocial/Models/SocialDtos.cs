namespace Jellyfin.Plugin.SchildiSocial.Models;

/// <summary>Capabilities and defaults exposed via <c>GET /SchildiSocial/Info</c>.</summary>
public sealed class SocialPluginInfoDto
{
    /// <summary>Gets or sets the plugin name.</summary>
    public string PluginName { get; set; } = "SchildiSocial";

    /// <summary>Gets or sets the plugin version.</summary>
    public string Version { get; set; } = "2.0.0";

    /// <summary>Gets or sets whether favorites are shared by default.</summary>
    public bool ShareFavoritesByDefault { get; set; }

    /// <summary>Gets or sets whether likes are shared by default.</summary>
    public bool ShareLikesByDefault { get; set; }

    /// <summary>Gets or sets whether dislikes are shared by default.</summary>
    public bool ShareDislikesByDefault { get; set; }

    /// <summary>Gets or sets whether item comments are enabled.</summary>
    public bool CommentsEnabled { get; set; }

    /// <summary>Gets or sets whether scene moments, post-credits &amp; chapter labels are enabled.</summary>
    public bool MomentsEnabled { get; set; }

    /// <summary>Gets or sets whether book-club quotes are enabled.</summary>
    public bool BookQuotesEnabled { get; set; }

    /// <summary>Gets or sets whether users may override their own privacy preferences.</summary>
    public bool AllowUserPrivacyOverrides { get; set; }

    /// <summary>Gets or sets max comment/note length.</summary>
    public int MaxCommentLength { get; set; }

    /// <summary>Gets or sets max batch item count.</summary>
    public int MaxBatchSize { get; set; }
}

/// <summary>Compact Jellyfin user summary.</summary>
public sealed class SocialUserDto
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets display username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets optional image tag.</summary>
    public string? PrimaryImageTag { get; set; }
}

/// <summary>Combined favorite/like reaction from one user on an item.</summary>
public sealed class UserReactionDto
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets optional image tag.</summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>Gets or sets whether the user favorited the item.</summary>
    public bool IsFavorite { get; set; }

    /// <summary>Gets or sets thumbs up (true), thumbs down (false), or null.</summary>
    public bool? Likes { get; set; }
}

/// <summary>Aggregated social counts for an item.</summary>
public sealed class ItemSocialCountsDto
{
    /// <summary>Gets or sets favorite count.</summary>
    public int FavoriteCount { get; set; }

    /// <summary>Gets or sets like count.</summary>
    public int LikeCount { get; set; }

    /// <summary>Gets or sets dislike count.</summary>
    public int DislikeCount { get; set; }

    /// <summary>Gets or sets count of users with positive signals.</summary>
    public int PositiveUserCount { get; set; }

    /// <summary>Gets or sets comment count.</summary>
    public int CommentCount { get; set; }

    /// <summary>Gets or sets shared/visible moment count.</summary>
    public int MomentCount { get; set; }
}

/// <summary>Complete social response for a single item (<c>GET /SchildiSocial/Items/{itemId}</c>).</summary>
public sealed class ItemSocialResponseDto
{
    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets users who favorited this item.</summary>
    public IReadOnlyList<SocialUserDto> FavoritedBy { get; set; } = [];

    /// <summary>Gets or sets users who liked this item.</summary>
    public IReadOnlyList<SocialUserDto> LikedBy { get; set; } = [];

    /// <summary>Gets or sets users who disliked this item.</summary>
    public IReadOnlyList<SocialUserDto> DislikedBy { get; set; } = [];

    /// <summary>Gets or sets combined reactions.</summary>
    public IReadOnlyList<UserReactionDto> Reactions { get; set; } = [];

    /// <summary>Gets or sets item comments.</summary>
    public IReadOnlyList<ItemCommentDto> Comments { get; set; } = [];

    /// <summary>Gets or sets item counts.</summary>
    public ItemSocialCountsDto Counts { get; set; } = new();
}

/// <summary>Batch query request for <c>POST /SchildiSocial/Items/Batch</c>.</summary>
public sealed class BatchSocialRequestDto
{
    /// <summary>Gets or sets item IDs.</summary>
    public IReadOnlyList<Guid> ItemIds { get; set; } = [];

    /// <summary>Gets or sets whether caller's own reaction is included.</summary>
    public bool IncludeSelf { get; set; }

    /// <summary>Gets or sets whether comments are included in batch results.</summary>
    public bool IncludeComments { get; set; }
}

/// <summary>Compact per-item summary in a batch response.</summary>
public sealed class ItemSocialSummaryDto
{
    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets favoriting users.</summary>
    public IReadOnlyList<SocialUserDto> FavoritedBy { get; set; } = [];

    /// <summary>Gets or sets liking users.</summary>
    public IReadOnlyList<SocialUserDto> LikedBy { get; set; } = [];

    /// <summary>Gets or sets disliking users.</summary>
    public IReadOnlyList<SocialUserDto> DislikedBy { get; set; } = [];

    /// <summary>Gets or sets combined reactions.</summary>
    public IReadOnlyList<UserReactionDto> Reactions { get; set; } = [];

    /// <summary>Gets or sets optional comments.</summary>
    public IReadOnlyList<ItemCommentDto>? Comments { get; set; }

    /// <summary>Gets or sets item counts.</summary>
    public ItemSocialCountsDto Counts { get; set; } = new();
}

/// <summary>Response for <c>POST /SchildiSocial/Items/Batch</c>.</summary>
public sealed class BatchSocialResponseDto
{
    /// <summary>Gets or sets summaries.</summary>
    public IReadOnlyList<ItemSocialSummaryDto> Items { get; set; } = [];

    /// <summary>Gets or sets total record count.</summary>
    public int TotalRecordCount { get; set; }
}

/// <summary>Popular item entry returned by <c>GET /SchildiSocial/Items/Popular</c>.</summary>
public sealed class PopularItemDto
{
    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets item type.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets optional production year.</summary>
    public int? ProductionYear { get; set; }

    /// <summary>Gets or sets favoriting users.</summary>
    public IReadOnlyList<SocialUserDto> FavoritedBy { get; set; } = [];

    /// <summary>Gets or sets liking users.</summary>
    public IReadOnlyList<SocialUserDto> LikedBy { get; set; } = [];

    /// <summary>Gets or sets reactions.</summary>
    public IReadOnlyList<UserReactionDto> Reactions { get; set; } = [];

    /// <summary>Gets or sets counts.</summary>
    public ItemSocialCountsDto Counts { get; set; } = new();

    /// <summary>Gets or sets streamed hours across server users.</summary>
    public double StreamedHours { get; set; }

    /// <summary>Gets or sets streamed seconds across server users.</summary>
    public long StreamedSeconds { get; set; }

    /// <summary>Gets or sets completed play count across server users.</summary>
    public int PlayCount { get; set; }

    /// <summary>Gets or sets combined popularity ranking score.</summary>
    public double PopularityScore { get; set; }
}
