namespace Jellyfin.Plugin.SchildiConnect.Models;

/// <summary>Quick reaction / acknowledgement sent back on a direct recommendation.</summary>
public sealed class MessageReactionDto
{
    /// <summary>Gets or sets the reaction kind (Watched, Watchlisted, Thanks, Reply).</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets an optional short reply note.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets the UTC timestamp of the reaction.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Direct media recommendation sent between two users on the server.</summary>
public sealed class DirectMessageDto
{
    /// <summary>Gets or sets the message ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the recommended item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item metadata.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets the sender.</summary>
    public ConnectUserDto Sender { get; set; } = new();

    /// <summary>Gets or sets the recipient.</summary>
    public ConnectUserDto Recipient { get; set; } = new();

    /// <summary>Gets or sets the optional personal note.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets whether the note contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets the optional start timestamp in ticks.</summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>Gets or sets the creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets when the recipient read the message.</summary>
    public DateTimeOffset? ReadAtUtc { get; set; }

    /// <summary>Gets or sets the optional recipient reaction/reply.</summary>
    public MessageReactionDto? Reaction { get; set; }

    /// <summary>Gets or sets whether the caller can delete this message.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>Paginated list of direct recommendations.</summary>
public sealed class MessageListResponseDto
{
    /// <summary>Gets or sets the page of messages.</summary>
    public IReadOnlyList<DirectMessageDto> Items { get; set; } = [];

    /// <summary>Gets or sets total matching count.</summary>
    public int TotalRecordCount { get; set; }

    /// <summary>Gets or sets current unread inbox count for the caller.</summary>
    public int UnreadCount { get; set; }
}

/// <summary>Payload for <c>POST /SchildiConnect/Messages</c>.</summary>
public sealed class SendMessageRequest
{
    /// <summary>Gets or sets the target item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the recipient user IDs.</summary>
    public IReadOnlyList<Guid> RecipientUserIds { get; set; } = [];

    /// <summary>Gets or sets an optional personal note.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets whether the note contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets an optional playback start position in ticks.</summary>
    public long? StartPositionTicks { get; set; }
}

/// <summary>Response for <c>POST /SchildiConnect/Messages</c>.</summary>
public sealed class SendMessageResponseDto
{
    /// <summary>Gets or sets created messages.</summary>
    public IReadOnlyList<DirectMessageDto> Messages { get; set; } = [];

    /// <summary>Gets or sets recipient user IDs skipped due to privacy/permissions.</summary>
    public IReadOnlyList<Guid> SkippedRecipientUserIds { get; set; } = [];
}

/// <summary>Payload for <c>POST /SchildiConnect/Messages/{id}/React</c>.</summary>
public sealed class ReactToMessageRequest
{
    /// <summary>Gets or sets the reaction kind (Watched, Watchlisted, Thanks, Reply).</summary>
    public string Kind { get; set; } = "Thanks";

    /// <summary>Gets or sets an optional short reply note.</summary>
    public string? Note { get; set; }
}

/// <summary>Short share link metadata returned by authenticated Share endpoints.</summary>
public sealed class ShareLinkDto
{
    /// <summary>Gets or sets the short alphanumeric code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the relative bridge path (/SchildiConnect/s/{code}).</summary>
    public string SharePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the full public URL when configured.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>Gets or sets the Schildi app deep-link URI.</summary>
    public string AppUri { get; set; } = string.Empty;

    /// <summary>Gets or sets the Jellyfin Web relative route.</summary>
    public string WebPath { get; set; } = string.Empty;

    /// <summary>Gets or sets the server SystemId.</summary>
    public string ServerId { get; set; } = string.Empty;

    /// <summary>Gets or sets the shared item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets shared item metadata.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets the creator.</summary>
    public ConnectUserDto Creator { get; set; } = new();

    /// <summary>Gets or sets the optional note.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets whether the note contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets the optional start timestamp in ticks.</summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets optional expiration time.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; set; }

    /// <summary>Gets or sets whether the caller may revoke this link.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>Payload for <c>POST /SchildiConnect/Shares</c>.</summary>
public sealed class CreateShareLinkRequest
{
    /// <summary>Gets or sets the item ID to share.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets an optional note.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets whether the note contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets an optional start timestamp in ticks.</summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>Gets or sets optional expiry override in days (0 = never).</summary>
    public int? ExpiresInDays { get; set; }
}

/// <summary>Privacy-safe minimal data for anonymous HTML bridge pages.</summary>
public sealed class BridgeRenderData
{
    /// <summary>Gets or sets the short share or vote code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets Jellyfin's SystemId.</summary>
    public string ServerId { get; set; } = string.Empty;

    /// <summary>Gets or sets Jellyfin's friendly server name.</summary>
    public string ServerName { get; set; } = string.Empty;

    /// <summary>Gets or sets optional target item ID (share bridge only).</summary>
    public Guid? ItemId { get; set; }
}
