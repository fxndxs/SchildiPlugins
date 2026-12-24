namespace Jellyfin.Plugin.SchildiConnect.Models;

/// <summary>Capabilities, identity, and module flags exposed via <c>GET /SchildiConnect/Info</c>.</summary>
public sealed class ConnectPluginInfoDto
{
    /// <summary>Gets or sets the plugin display name.</summary>
    public string PluginName { get; set; } = "SchildiConnect";

    /// <summary>Gets or sets the plugin version string.</summary>
    public string Version { get; set; } = "2.0.0";

    /// <summary>Gets or sets Jellyfin's native server SystemId.</summary>
    public string ServerId { get; set; } = string.Empty;

    /// <summary>Gets or sets Jellyfin's friendly server name.</summary>
    public string ServerName { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional public base URL configured by the admin.</summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>Gets or sets the optional Seerr address configured by the admin.</summary>
    public string? SeerrUrl { get; set; }

    /// <summary>Gets or sets whether direct recommendations are enabled.</summary>
    public bool DirectMessagesEnabled { get; set; }

    /// <summary>Gets or sets whether share links and QR bridges are enabled.</summary>
    public bool ShareLinksEnabled { get; set; }

    /// <summary>Gets or sets whether movie-night voting and match-finder are enabled.</summary>
    public bool VotingEnabled { get; set; }

    /// <summary>Gets or sets whether file/playback issue reporting is enabled.</summary>
    public bool IssueReportsEnabled { get; set; }

    /// <summary>Gets or sets whether lightweight media requests are enabled.</summary>
    public bool MediaRequestsEnabled { get; set; }

    /// <summary>Gets or sets whether admin announcements are enabled.</summary>
    public bool AnnouncementsEnabled { get; set; }

    /// <summary>Gets or sets whether the release radar feed is enabled.</summary>
    public bool ReleaseRadarEnabled { get; set; }

    /// <summary>Gets or sets whether live ISessionManager notifications are enabled.</summary>
    public bool LiveNotificationsEnabled { get; set; }

    /// <summary>Gets or sets whether users may override their privacy preferences.</summary>
    public bool AllowUserPrivacyOverrides { get; set; }

    /// <summary>Gets or sets whether new titles are locked until their QR code is scanned; only filled for users who may manage locked titles.</summary>
    public bool? LockNewItems { get; set; }

    /// <summary>Gets or sets whether the calling user has administrator privileges.</summary>
    public bool IsAdmin { get; set; }

    /// <summary>Gets or sets the maximum message length.</summary>
    public int MaxMessageLength { get; set; }

    /// <summary>Gets or sets the maximum recipients per send.</summary>
    public int MaxRecipientsPerSend { get; set; }

    /// <summary>Gets or sets default share link expiry days (0 = never).</summary>
    public int DefaultShareExpirationDays { get; set; }
}

/// <summary>Compact Jellyfin user summary used across SchildiConnect responses.</summary>
public sealed class ConnectUserDto
{
    /// <summary>Gets or sets the user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the display name.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional primary image tag for UserImage URLs.</summary>
    public string? PrimaryImageTag { get; set; }
}

/// <summary>Lightweight media metadata attached to recommendations, shares, votes, and alerts.</summary>
public sealed class SharedItemSummaryDto
{
    /// <summary>Gets or sets the item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the display name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the Jellyfin item type (Movie, Series, Episode, Book, Audio, etc.).</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional release year.</summary>
    public int? ProductionYear { get; set; }

    /// <summary>Gets or sets the optional parent series name.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets the optional parent series ID.</summary>
    public Guid? SeriesId { get; set; }

    /// <summary>Gets or sets the optional season number.</summary>
    public int? SeasonNumber { get; set; }

    /// <summary>Gets or sets the optional episode number.</summary>
    public int? EpisodeNumber { get; set; }

    /// <summary>Gets or sets the optional runtime in ticks.</summary>
    public long? RunTimeTicks { get; set; }
}

/// <summary>Effective privacy preferences for the authenticated user.</summary>
public sealed class ConnectPreferencesDto
{
    /// <summary>Gets or sets whether this user accepts direct recommendations and vote invites.</summary>
    public bool AcceptMessages { get; set; }

    /// <summary>Gets or sets whether this user receives live session notifications.</summary>
    public bool ReceiveLiveNotifications { get; set; }

    /// <summary>Gets or sets whether release radar auto-tracks watched/favorited series.</summary>
    public bool AutoTrackWatchedSeries { get; set; }

    /// <summary>Gets or sets whether overrides are permitted by server policy.</summary>
    public bool CanOverride { get; set; }

    /// <summary>Gets or sets explicit override for accepting messages (null = server default).</summary>
    public bool? AcceptMessagesOverride { get; set; }

    /// <summary>Gets or sets explicit override for live notifications (null = server default).</summary>
    public bool? ReceiveLiveNotificationsOverride { get; set; }

    /// <summary>Gets or sets explicit override for auto-tracking watched series (null = true).</summary>
    public bool? AutoTrackWatchedSeriesOverride { get; set; }
}

/// <summary>Payload for <c>PUT /SchildiConnect/Preferences</c>.</summary>
public sealed class UpdateConnectPreferencesRequest
{
    /// <summary>Gets or sets explicit override for accepting messages.</summary>
    public bool? AcceptMessages { get; set; }

    /// <summary>Gets or sets explicit override for live notifications.</summary>
    public bool? ReceiveLiveNotifications { get; set; }

    /// <summary>Gets or sets explicit override for auto-tracking watched series.</summary>
    public bool? AutoTrackWatchedSeries { get; set; }
}

/// <summary>Outcome classification for service operations.</summary>
public enum ConnectOperationStatus
{
    /// <summary>Succeeded.</summary>
    Ok,

    /// <summary>Invalid request payload or parameter.</summary>
    BadRequest,

    /// <summary>Caller lacks permission or feature is disabled.</summary>
    Forbidden,

    /// <summary>Target entity not found or inaccessible.</summary>
    NotFound
}

/// <summary>Typed service operation result.</summary>
public sealed class ConnectOperationResult<T>
{
    private ConnectOperationResult(ConnectOperationStatus status, T? value, string? error)
    {
        Status = status;
        Value = value;
        Error = error;
    }

    /// <summary>Gets the operation status.</summary>
    public ConnectOperationStatus Status { get; }

    /// <summary>Gets the result value when successful.</summary>
    public T? Value { get; }

    /// <summary>Gets the error detail when unsuccessful.</summary>
    public string? Error { get; }

    /// <summary>Creates a successful result.</summary>
    public static ConnectOperationResult<T> Ok(T value) => new(ConnectOperationStatus.Ok, value, null);

    /// <summary>Creates a 400 BadRequest result.</summary>
    public static ConnectOperationResult<T> BadRequest(string error) => new(ConnectOperationStatus.BadRequest, default, error);

    /// <summary>Creates a 403 Forbidden result.</summary>
    public static ConnectOperationResult<T> Forbidden(string error) => new(ConnectOperationStatus.Forbidden, default, error);

    /// <summary>Creates a 404 NotFound result.</summary>
    public static ConnectOperationResult<T> NotFound(string error) => new(ConnectOperationStatus.NotFound, default, error);
}
