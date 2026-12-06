using System.ComponentModel.DataAnnotations;

namespace Jellyfin.Plugin.SchildiRating.Models;

/// <summary>
/// Minimal representation of a Jellyfin user who reacted to or commented on an item.
/// Use Jellyfin 12's native image endpoint (<c>/UserImage?userId={userId}&amp;tag={primaryImageTag}</c>) to display avatars.
/// </summary>
public sealed class SocialUserDto
{
    /// <summary>
    /// Gets or sets the Jellyfin user ID.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin username.
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin profile image tag, if the user has a profile image.
    /// </summary>
    public string? PrimaryImageTag { get; set; }
}

/// <summary>
/// Combined native Jellyfin favorite and like state for one user on an item.
/// </summary>
public sealed class UserReactionDto
{
    /// <summary>
    /// Gets or sets the Jellyfin user ID.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin username.
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin profile image tag, if present.
    /// </summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user marked the item as a native Jellyfin favorite (heart).
    /// </summary>
    public bool IsFavorite { get; set; }

    /// <summary>
    /// Gets or sets the user's native Jellyfin like state (<c>true</c> = liked, <c>false</c> = disliked, <c>null</c> = unset or hidden by privacy).
    /// </summary>
    public bool? Likes { get; set; }
}

/// <summary>
/// Aggregate counts for an item's shared social activity.
/// </summary>
public sealed class ItemSocialCountsDto
{
    /// <summary>
    /// Gets or sets the number of included users who favorited the item.
    /// </summary>
    public int FavoriteCount { get; set; }

    /// <summary>
    /// Gets or sets the number of included users who liked the item (<c>Likes == true</c>).
    /// </summary>
    public int LikeCount { get; set; }

    /// <summary>
    /// Gets or sets the number of included users who disliked the item (<c>Likes == false</c>).
    /// </summary>
    public int DislikeCount { get; set; }

    /// <summary>
    /// Gets or sets the number of distinct included users who favorited or liked the item.
    /// </summary>
    public int PositiveUserCount { get; set; }

    /// <summary>
    /// Gets or sets the total number of comments on the item.
    /// </summary>
    public int CommentCount { get; set; }
}

/// <summary>
/// Full social information for a single Jellyfin item.
/// </summary>
public sealed class ItemSocialResponseDto
{
    /// <summary>
    /// Gets or sets the Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets users who marked this item as a native Jellyfin favorite.
    /// </summary>
    public IReadOnlyList<SocialUserDto> FavoritedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets users who set a native Jellyfin like (<c>Likes == true</c>) on this item.
    /// </summary>
    public IReadOnlyList<SocialUserDto> LikedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets users who set a native Jellyfin dislike (<c>Likes == false</c>) on this item.
    /// </summary>
    public IReadOnlyList<SocialUserDto> DislikedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets deduplicated per-user reactions combining favorite and like state.
    /// Ideal for rendering strings such as "User X and 2 others also like this".
    /// </summary>
    public IReadOnlyList<UserReactionDto> Reactions { get; set; } = [];

    /// <summary>
    /// Gets or sets comments written on this item.
    /// </summary>
    public IReadOnlyList<ItemCommentDto> Comments { get; set; } = [];

    /// <summary>
    /// Gets or sets aggregate counts for this item.
    /// </summary>
    public ItemSocialCountsDto Counts { get; set; } = new();
}

/// <summary>
/// Request payload for fetching social summaries across multiple items in one batch call.
/// </summary>
public sealed class BatchSocialRequestDto
{
    /// <summary>
    /// Gets or sets the Jellyfin item IDs to query.
    /// </summary>
    [Required]
    public IReadOnlyList<Guid> ItemIds { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the requesting user's own favorite/like state should be included.
    /// Defaults to <c>false</c> so responses directly show what other users like.
    /// </summary>
    public bool IncludeSelf { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether full comments should be included in each item summary.
    /// Defaults to <c>false</c> (counts are always included).
    /// </summary>
    public bool IncludeComments { get; set; } = false;
}

/// <summary>
/// Social summary for an item inside a batch response.
/// </summary>
public sealed class ItemSocialSummaryDto
{
    /// <summary>
    /// Gets or sets the Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets users who favorited the item.
    /// </summary>
    public IReadOnlyList<SocialUserDto> FavoritedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets users who liked the item.
    /// </summary>
    public IReadOnlyList<SocialUserDto> LikedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets users who disliked the item.
    /// </summary>
    public IReadOnlyList<SocialUserDto> DislikedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets deduplicated per-user reactions.
    /// </summary>
    public IReadOnlyList<UserReactionDto> Reactions { get; set; } = [];

    /// <summary>
    /// Gets or sets aggregate counts.
    /// </summary>
    public ItemSocialCountsDto Counts { get; set; } = new();

    /// <summary>
    /// Gets or sets optional comments when <see cref="BatchSocialRequestDto.IncludeComments"/> is <c>true</c>.
    /// </summary>
    public IReadOnlyList<ItemCommentDto>? Comments { get; set; }
}

/// <summary>
/// Response payload for a batch social query.
/// Follows Jellyfin's standard <c>Items</c> + <c>TotalRecordCount</c> shape.
/// </summary>
public sealed class BatchSocialResponseDto
{
    /// <summary>
    /// Gets or sets the social summaries for visible requested items.
    /// Items that do not exist or are not visible to the current user are omitted.
    /// </summary>
    public IReadOnlyList<ItemSocialSummaryDto> Items { get; set; } = [];

    /// <summary>
    /// Gets the total number of returned item summaries.
    /// </summary>
    public int TotalRecordCount => Items.Count;
}

/// <summary>
/// Represents an item that is popular among server users based on native favorites, likes, and streamed watch time.
/// </summary>
public sealed class PopularItemDto
{
    /// <summary>
    /// Gets or sets the Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the item display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin <c>BaseItemKind</c> string (e.g. Movie, Series, Episode).
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the production year, if available.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets users who favorited the item.
    /// </summary>
    public IReadOnlyList<SocialUserDto> FavoritedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets users who liked the item.
    /// </summary>
    public IReadOnlyList<SocialUserDto> LikedBy { get; set; } = [];

    /// <summary>
    /// Gets or sets deduplicated per-user reactions.
    /// </summary>
    public IReadOnlyList<UserReactionDto> Reactions { get; set; } = [];

    /// <summary>
    /// Gets or sets aggregate counts.
    /// </summary>
    public ItemSocialCountsDto Counts { get; set; } = new();

    /// <summary>
    /// Gets or sets total streamed hours across included server users derived from native Jellyfin playback data
    /// (<c>PlayCount</c>, <c>PlaybackPositionTicks</c>, and <c>RunTimeTicks</c>, rolled up from episodes for series).
    /// </summary>
    public double StreamedHours { get; set; }

    /// <summary>
    /// Gets or sets total streamed seconds across included server users.
    /// </summary>
    public long StreamedSeconds { get; set; }

    /// <summary>
    /// Gets or sets total completed plays across included server users (episode plays summed for series).
    /// </summary>
    public int PlayCount { get; set; }

    /// <summary>
    /// Gets or sets the combined popularity score blending shared favorites/likes and streamed hours.
    /// </summary>
    public double PopularityScore { get; set; }
}

/// <summary>
/// Plugin capability and version metadata returned for client auto-discovery.
/// </summary>
public sealed class SocialPluginInfoDto
{
    /// <summary>
    /// Gets or sets the plugin name.
    /// </summary>
    public string PluginName { get; set; } = "SchildiRating";

    /// <summary>
    /// Gets or sets the plugin version string.
    /// </summary>
    public string Version { get; set; } = "1.1.0";

    /// <summary>
    /// Gets or sets a value indicating whether favorite sharing is enabled by default.
    /// </summary>
    public bool ShareFavoritesByDefault { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether like sharing is enabled by default.
    /// </summary>
    public bool ShareLikesByDefault { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether dislike sharing is enabled by default.
    /// </summary>
    public bool ShareDislikesByDefault { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether comments are enabled on this server.
    /// </summary>
    public bool CommentsEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether users can customize their own sharing preferences.
    /// </summary>
    public bool AllowUserPrivacyOverrides { get; set; }

    /// <summary>
    /// Gets or sets the maximum allowed character length for comments.
    /// </summary>
    public int MaxCommentLength { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of items accepted per batch request.
    /// </summary>
    public int MaxBatchSize { get; set; }
}
