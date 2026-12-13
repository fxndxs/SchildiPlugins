namespace Jellyfin.Plugin.SchildiMessage.Models;

/// <summary>
/// Plugin capability and configuration metadata returned by <c>GET /SchildiMessage/Info</c>
/// for client auto-discovery.
/// </summary>
public sealed class MessagePluginInfoDto
{
    /// <summary>
    /// Gets or sets the plugin name (<c>SchildiMessage</c>).
    /// </summary>
    public string PluginName { get; set; } = "SchildiMessage";

    /// <summary>
    /// Gets or sets the plugin version string.
    /// </summary>
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// Gets or sets the unique Jellyfin server ID (<c>IApplicationHost.SystemId</c>).
    /// </summary>
    public string ServerId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin server display name (<c>IServerApplicationHost.FriendlyName</c>).
    /// </summary>
    public string ServerName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional admin-configured public base URL for share links and QR codes.
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether direct messages between server users are enabled.
    /// </summary>
    public bool DirectMessagesEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether short share links and the HTML bridge are enabled.
    /// </summary>
    public bool ShareLinksEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether live session notifications are enabled server-wide.
    /// </summary>
    public bool LiveNotificationsEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether users may override their own privacy preferences.
    /// </summary>
    public bool AllowUserPrivacyOverrides { get; set; }

    /// <summary>
    /// Gets or sets the maximum allowed character length for optional notes.
    /// </summary>
    public int MaxMessageLength { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of recipients per send request.
    /// </summary>
    public int MaxRecipientsPerSend { get; set; }

    /// <summary>
    /// Gets or sets the default share-link expiration in days (0 = never expires).
    /// </summary>
    public int DefaultShareExpirationDays { get; set; }
}

/// <summary>
/// Lightweight representation of a Jellyfin user (sender or recipient).
/// Avatars can be loaded natively via <c>/UserImage?userId={UserId}&amp;tag={PrimaryImageTag}</c>.
/// </summary>
public sealed class MessageUserDto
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
    /// Gets or sets the native Jellyfin primary image tag (avatar), if set.
    /// </summary>
    public string? PrimaryImageTag { get; set; }
}

/// <summary>
/// Lightweight summary of a referenced Jellyfin media item for inbox, sent list, and resolved share links.
/// </summary>
public sealed class SharedItemSummaryDto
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
    /// Gets or sets the native Jellyfin <c>BaseItemKind</c> name (e.g. <c>Movie</c>, <c>Series</c>, <c>Season</c>, <c>Episode</c>).
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the production year, if available.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets the parent series name for episodes and seasons.
    /// </summary>
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets the parent series ID for episodes and seasons.
    /// </summary>
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or sets the season number (e.g. <c>1</c>) for seasons and episodes.
    /// </summary>
    public int? SeasonNumber { get; set; }

    /// <summary>
    /// Gets or sets the episode number (e.g. <c>4</c>) for episodes.
    /// </summary>
    public int? EpisodeNumber { get; set; }

    /// <summary>
    /// Gets or sets the item runtime in ticks, if available.
    /// </summary>
    public long? RunTimeTicks { get; set; }
}

/// <summary>
/// Request payload for sending a media recommendation to one or more users on the same server.
/// </summary>
public sealed class SendMessageRequestDto
{
    /// <summary>
    /// Gets or sets the Jellyfin item ID to recommend.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the target recipient user IDs.
    /// </summary>
    public IReadOnlyList<Guid> RecipientUserIds { get; set; } = [];

    /// <summary>
    /// Gets or sets an optional personal note accompanying the recommendation.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the optional note contains spoilers.
    /// </summary>
    public bool IsSpoiler { get; set; }

    /// <summary>
    /// Gets or sets an optional playback start position in Jellyfin ticks (10,000,000 ticks = 1 second).
    /// </summary>
    public long? StartPositionTicks { get; set; }
}

/// <summary>
/// Response payload returned after sending a recommendation.
/// </summary>
public sealed class SendMessageResponseDto
{
    /// <summary>
    /// Gets or sets the created messages delivered to eligible recipients.
    /// </summary>
    public IReadOnlyList<DirectMessageDto> Messages { get; set; } = [];

    /// <summary>
    /// Gets or sets recipient IDs that were skipped because the user was ineligible or lacked item access.
    /// </summary>
    public IReadOnlyList<Guid> SkippedRecipientUserIds { get; set; } = [];
}

/// <summary>
/// A single direct media recommendation between two users on the server.
/// </summary>
public sealed class DirectMessageDto
{
    /// <summary>
    /// Gets or sets the unique message ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the referenced item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets lightweight metadata of the referenced Jellyfin item.
    /// </summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>
    /// Gets or sets the sender user metadata.
    /// </summary>
    public MessageUserDto Sender { get; set; } = new();

    /// <summary>
    /// Gets or sets the recipient user metadata.
    /// </summary>
    public MessageUserDto Recipient { get; set; } = new();

    /// <summary>
    /// Gets or sets the optional personal note.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the note is marked as a spoiler.
    /// </summary>
    public bool IsSpoiler { get; set; }

    /// <summary>
    /// Gets or sets the optional start playback position in Jellyfin ticks.
    /// </summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the recipient read the message, or <see langword="null"/> if unread.
    /// </summary>
    public DateTimeOffset? ReadAtUtc { get; set; }

    /// <summary>
    /// Gets a value indicating whether the message has been read.
    /// </summary>
    public bool IsRead => ReadAtUtc.HasValue;

    /// <summary>
    /// Gets or sets a value indicating whether the requesting user may delete/recall this message.
    /// </summary>
    public bool CanDelete { get; set; }
}

/// <summary>
/// Paginated inbox or sent message list response.
/// </summary>
public sealed class MessageListResponseDto
{
    /// <summary>
    /// Gets or sets the returned messages for the current page.
    /// </summary>
    public IReadOnlyList<DirectMessageDto> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the total number of visible matching messages.
    /// </summary>
    public int TotalRecordCount { get; set; }

    /// <summary>
    /// Gets or sets the total number of unread messages in the user's inbox.
    /// </summary>
    public int UnreadCount { get; set; }
}

/// <summary>
/// Request payload for creating a short share link / QR target for an item.
/// </summary>
public sealed class CreateShareLinkRequestDto
{
    /// <summary>
    /// Gets or sets the Jellyfin item ID to share.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets an optional personal note attached to the share link (only revealed after authentication).
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the optional note contains spoilers.
    /// </summary>
    public bool IsSpoiler { get; set; }

    /// <summary>
    /// Gets or sets an optional playback start position in Jellyfin ticks.
    /// </summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>
    /// Gets or sets an optional expiration in days (0 = never expires; null = use server default).
    /// </summary>
    public int? ExpiresInDays { get; set; }
}

/// <summary>
/// Share link metadata returned when creating, listing, or resolving a short share link.
/// </summary>
public sealed class ShareLinkDto
{
    /// <summary>
    /// Gets or sets the short URL-safe share code.
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the relative bridge path (e.g. <c>/SchildiMessage/s/k9X2mP7q</c>).
    /// </summary>
    public string SharePath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the full public bridge URL when resolvable (admin <c>PublicBaseUrl</c> or request origin).
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    /// Gets or sets the direct Schildi app URI (<c>schildi://share/{code}?serverId={serverId}</c>).
    /// </summary>
    public string AppUri { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the relative Jellyfin Web details path (<c>/web/#/details?id={itemId}&amp;serverId={serverId}</c>).
    /// </summary>
    public string WebPath { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the server ID this share belongs to.
    /// </summary>
    public string ServerId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the referenced item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets lightweight metadata of the shared item.
    /// </summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>
    /// Gets or sets the creator user metadata.
    /// </summary>
    public MessageUserDto Creator { get; set; } = new();

    /// <summary>
    /// Gets or sets the optional personal note.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the note is marked as a spoiler.
    /// </summary>
    public bool IsSpoiler { get; set; }

    /// <summary>
    /// Gets or sets the optional playback start position in Jellyfin ticks.
    /// </summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the optional UTC expiration timestamp.
    /// </summary>
    public DateTimeOffset? ExpiresAtUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the requesting user may revoke this share link.
    /// </summary>
    public bool CanDelete { get; set; }
}

/// <summary>
/// Minimal, privacy-preserving data rendered by the anonymous HTML bridge page (<c>GET /SchildiMessage/s/{code}</c>).
/// Never exposes private titles, posters, senders, or notes.
/// </summary>
public sealed class ShareBridgeViewModel
{
    /// <summary>
    /// Gets or sets the short share code.
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin item ID (opaque GUID used for the Jellyfin Web deep link).
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the unique Jellyfin server ID.
    /// </summary>
    public string ServerId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the public Jellyfin server display name.
    /// </summary>
    public string ServerName { get; set; } = string.Empty;
}

/// <summary>
/// Effective messaging privacy preferences for the requesting user.
/// </summary>
public sealed class MessageUserPreferencesDto
{
    /// <summary>
    /// Gets or sets a value indicating whether the user accepts direct recommendations from other server users.
    /// </summary>
    public bool AcceptMessages { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user receives live session notifications when a recommendation arrives.
    /// </summary>
    public bool ReceiveLiveNotifications { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the server allows the user to override these preferences.
    /// </summary>
    public bool CanOverride { get; set; }

    /// <summary>
    /// Gets or sets the user's explicit override for <see cref="AcceptMessages"/> (<see langword="null"/> = server default).
    /// </summary>
    public bool? AcceptMessagesOverride { get; set; }

    /// <summary>
    /// Gets or sets the user's explicit override for <see cref="ReceiveLiveNotifications"/> (<see langword="null"/> = server default).
    /// </summary>
    public bool? ReceiveLiveNotificationsOverride { get; set; }
}

/// <summary>
/// Request payload for updating the requesting user's messaging preferences.
/// </summary>
public sealed class UpdateMessageUserPreferencesRequestDto
{
    /// <summary>
    /// Gets or sets whether to accept direct recommendations (<see langword="null"/> resets to server default).
    /// </summary>
    public bool? AcceptMessages { get; set; }

    /// <summary>
    /// Gets or sets whether to receive live session notifications (<see langword="null"/> resets to server default).
    /// </summary>
    public bool? ReceiveLiveNotifications { get; set; }
}

/// <summary>
/// Operation outcome status for service-to-controller mapping.
/// </summary>
public enum MessageOperationStatus
{
    /// <summary>
    /// Operation succeeded.
    /// </summary>
    Ok = 0,

    /// <summary>
    /// Request validation failed.
    /// </summary>
    BadRequest = 1,

    /// <summary>
    /// Caller lacks permission or feature is disabled.
    /// </summary>
    Forbidden = 2,

    /// <summary>
    /// Target entity does not exist or is not visible to the caller.
    /// </summary>
    NotFound = 3
}

/// <summary>
/// Result wrapper returned by <c>IMessageService</c>.
/// </summary>
/// <typeparam name="T">Payload type on success.</typeparam>
public sealed class MessageOperationResult<T>
{
    private MessageOperationResult(MessageOperationStatus status, T? value, string? errorMessage)
    {
        Status = status;
        Value = value;
        ErrorMessage = errorMessage;
    }

    /// <summary>
    /// Gets the operation status.
    /// </summary>
    public MessageOperationStatus Status { get; }

    /// <summary>
    /// Gets the result payload when <see cref="Status"/> is <see cref="MessageOperationStatus.Ok"/>.
    /// </summary>
    public T? Value { get; }

    /// <summary>
    /// Gets the error message when the operation did not succeed.
    /// </summary>
    public string? ErrorMessage { get; }

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    public static MessageOperationResult<T> Ok(T value) => new(MessageOperationStatus.Ok, value, null);

    /// <summary>
    /// Creates a bad-request result.
    /// </summary>
    public static MessageOperationResult<T> BadRequest(string message) => new(MessageOperationStatus.BadRequest, default, message);

    /// <summary>
    /// Creates a forbidden result.
    /// </summary>
    public static MessageOperationResult<T> Forbidden(string message) => new(MessageOperationStatus.Forbidden, default, message);

    /// <summary>
    /// Creates a not-found result.
    /// </summary>
    public static MessageOperationResult<T> NotFound(string message) => new(MessageOperationStatus.NotFound, default, message);
}
