namespace Jellyfin.Plugin.SchildiMessage.Storage;

/// <summary>
/// Persisted record for a direct media recommendation between two users on the server.
/// </summary>
public sealed class DirectMessageRecord
{
    /// <summary>
    /// Gets or sets the unique message ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the referenced Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the sender's Jellyfin user ID.
    /// </summary>
    public Guid SenderUserId { get; set; }

    /// <summary>
    /// Gets or sets the recipient's Jellyfin user ID.
    /// </summary>
    public Guid RecipientUserId { get; set; }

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
    /// Gets or sets the UTC timestamp when the recipient read the message.
    /// </summary>
    public DateTimeOffset? ReadAtUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the recipient removed this message from their inbox.
    /// </summary>
    public bool HiddenByRecipient { get; set; }

    /// <summary>
    /// Returns a shallow copy of this record.
    /// </summary>
    public DirectMessageRecord Clone() => new()
    {
        Id = Id,
        ItemId = ItemId,
        SenderUserId = SenderUserId,
        RecipientUserId = RecipientUserId,
        Text = Text,
        IsSpoiler = IsSpoiler,
        StartPositionTicks = StartPositionTicks,
        CreatedAtUtc = CreatedAtUtc,
        ReadAtUtc = ReadAtUtc,
        HiddenByRecipient = HiddenByRecipient
    };
}

/// <summary>
/// Persisted record for a short share link / QR code bridge entry.
/// </summary>
public sealed class ShareLinkRecord
{
    /// <summary>
    /// Gets or sets the URL-safe random short code.
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the referenced Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the creator's Jellyfin user ID.
    /// </summary>
    public Guid CreatorUserId { get; set; }

    /// <summary>
    /// Gets or sets the optional personal note revealed only after authentication.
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
    /// Returns whether this share link has expired at <paramref name="utcNow"/>.
    /// </summary>
    public bool IsExpiredAt(DateTimeOffset utcNow) =>
        ExpiresAtUtc.HasValue && ExpiresAtUtc.Value <= utcNow;

    /// <summary>
    /// Returns a shallow copy of this record.
    /// </summary>
    public ShareLinkRecord Clone() => new()
    {
        Code = Code,
        ItemId = ItemId,
        CreatorUserId = CreatorUserId,
        Text = Text,
        IsSpoiler = IsSpoiler,
        StartPositionTicks = StartPositionTicks,
        CreatedAtUtc = CreatedAtUtc,
        ExpiresAtUtc = ExpiresAtUtc
    };
}

/// <summary>
/// Persisted per-user privacy overrides for SchildiMessage.
/// </summary>
public sealed class MessageUserPreferencesRecord
{
    /// <summary>
    /// Gets or sets whether the user accepts direct recommendations (<see langword="null"/> = server default).
    /// </summary>
    public bool? AcceptMessages { get; set; }

    /// <summary>
    /// Gets or sets whether the user receives live session notifications (<see langword="null"/> = server default).
    /// </summary>
    public bool? ReceiveLiveNotifications { get; set; }

    /// <summary>
    /// Gets a value indicating whether no override values are set.
    /// </summary>
    public bool IsEmpty => !AcceptMessages.HasValue && !ReceiveLiveNotifications.HasValue;

    /// <summary>
    /// Returns a shallow copy of this record.
    /// </summary>
    public MessageUserPreferencesRecord Clone() => new()
    {
        AcceptMessages = AcceptMessages,
        ReceiveLiveNotifications = ReceiveLiveNotifications
    };
}
