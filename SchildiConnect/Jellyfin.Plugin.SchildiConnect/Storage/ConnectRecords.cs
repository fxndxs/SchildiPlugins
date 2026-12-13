namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>Persisted direct recommendation record.</summary>
public sealed class DirectMessageRecord
{
    /// <summary>Gets or sets the message ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the target item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the sender user ID.</summary>
    public Guid SenderUserId { get; set; }

    /// <summary>Gets or sets the recipient user ID.</summary>
    public Guid RecipientUserId { get; set; }

    /// <summary>Gets or sets optional personal note.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets whether the note contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets optional start timestamp in ticks.</summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets read timestamp.</summary>
    public DateTimeOffset? ReadAtUtc { get; set; }

    /// <summary>Gets or sets optional recipient quick reaction kind.</summary>
    public string? ReactionKind { get; set; }

    /// <summary>Gets or sets optional recipient reply note.</summary>
    public string? ReactionNote { get; set; }

    /// <summary>Gets or sets reaction update timestamp.</summary>
    public DateTimeOffset? ReactionUpdatedAtUtc { get; set; }

    /// <summary>Gets or sets whether sender hid the message from Sent.</summary>
    public bool DeletedBySender { get; set; }

    /// <summary>Gets or sets whether recipient hid the message from Inbox.</summary>
    public bool DeletedByRecipient { get; set; }
}

/// <summary>Persisted short share link record.</summary>
public sealed class ShareLinkRecord
{
    /// <summary>Gets or sets the short alphanumeric code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the shared item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets creator user ID.</summary>
    public Guid CreatorUserId { get; set; }

    /// <summary>Gets or sets optional note.</summary>
    public string? Text { get; set; }

    /// <summary>Gets or sets whether the note contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets optional start timestamp in ticks.</summary>
    public long? StartPositionTicks { get; set; }

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets optional expiry time.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; set; }
}

/// <summary>Persisted user privacy overrides for SchildiConnect.</summary>
public sealed class UserConnectPreferencesRecord
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets explicit override for accepting direct messages/invites.</summary>
    public bool? AcceptMessages { get; set; }

    /// <summary>Gets or sets explicit override for receiving live session notifications.</summary>
    public bool? ReceiveLiveNotifications { get; set; }

    /// <summary>Gets or sets explicit override for release radar auto-tracking watched series.</summary>
    public bool? AutoTrackWatchedSeries { get; set; }
}

/// <summary>Persisted movie-night voting session.</summary>
public sealed class VoteSessionRecord
{
    /// <summary>Gets or sets the short session code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets session title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets host user ID.</summary>
    public Guid HostUserId { get; set; }

    /// <summary>Gets or sets status (Open or Closed).</summary>
    public string Status { get; set; } = "Open";

    /// <summary>Gets or sets participant user IDs.</summary>
    public List<Guid> ParticipantUserIds { get; set; } = [];

    /// <summary>Gets or sets candidate item IDs.</summary>
    public List<Guid> CandidateItemIds { get; set; } = [];

    /// <summary>Gets or sets ballots keyed by userIdN:itemIdN -> Yes|Maybe|No.</summary>
    public Dictionary<string, string> Ballots { get; set; } = [];

    /// <summary>Gets or sets winner item ID once closed.</summary>
    public Guid? WinnerItemId { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets optional close timestamp.</summary>
    public DateTimeOffset? ClosedAtUtc { get; set; }
}

/// <summary>Persisted swipe vote for the asynchronous match-finder.</summary>
public sealed class MatchSwipeRecord
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets whether user wants to watch this title.</summary>
    public bool WantToWatch { get; set; }

    /// <summary>Gets or sets timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Persisted playback/file issue ticket.</summary>
public sealed class IssueReportRecord
{
    /// <summary>Gets or sets ticket ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets reporter user ID.</summary>
    public Guid ReporterUserId { get; set; }

    /// <summary>Gets or sets category.</summary>
    public string Category { get; set; } = "Other";

    /// <summary>Gets or sets description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets status.</summary>
    public string Status { get; set; } = "Open";

    /// <summary>Gets or sets optional admin reply note.</summary>
    public string? AdminNote { get; set; }

    /// <summary>Gets or sets optional playback ticks.</summary>
    public long? PositionTicks { get; set; }

    /// <summary>Gets or sets optional audio track string.</summary>
    public string? AudioTrack { get; set; }

    /// <summary>Gets or sets optional subtitle track string.</summary>
    public string? SubtitleTrack { get; set; }

    /// <summary>Gets or sets optional play method.</summary>
    public string? PlayMethod { get; set; }

    /// <summary>Gets or sets optional client info.</summary>
    public string? ClientInfo { get; set; }

    /// <summary>Gets or sets server-resolved filename.</summary>
    public string? ServerFileName { get; set; }

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets update time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Persisted lightweight media request.</summary>
public sealed class MediaRequestRecord
{
    /// <summary>Gets or sets request ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets requester user ID.</summary>
    public Guid RequesterUserId { get; set; }

    /// <summary>Gets or sets requested title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets media type.</summary>
    public string MediaType { get; set; } = "Movie";

    /// <summary>Gets or sets optional year.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets optional TMDB ID.</summary>
    public string? TmdbId { get; set; }

    /// <summary>Gets or sets optional requester note.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets status.</summary>
    public string Status { get; set; } = "Pending";

    /// <summary>Gets or sets optional admin note.</summary>
    public string? AdminNote { get; set; }

    /// <summary>Gets or sets fulfilled item ID.</summary>
    public Guid? FulfilledItemId { get; set; }

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets update time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Persisted admin announcement.</summary>
public sealed class AnnouncementRecord
{
    /// <summary>Gets or sets announcement ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets author admin user ID.</summary>
    public Guid AuthorUserId { get; set; }

    /// <summary>Gets or sets title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets body text.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Gets or sets severity.</summary>
    public string Severity { get; set; } = "Info";

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets optional expiry time.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; set; }

    /// <summary>Gets or sets user IDs who dismissed this announcement.</summary>
    public List<Guid> DismissedByUserIds { get; set; } = [];
}

/// <summary>Persisted release radar subscription.</summary>
public sealed class RadarSubscriptionRecord
{
    /// <summary>Gets or sets subscription ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets subscribing user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets subscription kind (Series, Person, Artist, Author, Genre).</summary>
    public string Kind { get; set; } = "Series";

    /// <summary>Gets or sets target Jellyfin entity ID.</summary>
    public Guid? TargetId { get; set; }

    /// <summary>Gets or sets target display label.</summary>
    public string TargetName { get; set; } = string.Empty;

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>Persisted bundled release radar event.</summary>
public sealed class RadarFeedEventRecord
{
    /// <summary>Gets or sets event ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets target user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets deduplication bundle key (e.g. seriesId:season or itemId).</summary>
    public string BundleKey { get; set; } = string.Empty;

    /// <summary>Gets or sets primary item ID to open.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets headline.</summary>
    public string Headline { get; set; } = string.Empty;

    /// <summary>Gets or sets matching reason.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>Gets or sets bundled newly added item IDs.</summary>
    public List<Guid> BundledItemIds { get; set; } = [];

    /// <summary>Gets or sets last update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>Gets or sets whether user marked it as read.</summary>
    public bool IsRead { get; set; }
}
