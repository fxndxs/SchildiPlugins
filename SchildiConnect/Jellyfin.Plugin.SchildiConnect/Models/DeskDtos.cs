namespace Jellyfin.Plugin.SchildiConnect.Models;

/// <summary>Media or playback issue reported by a user directly from Schildi.</summary>
public sealed class IssueReportDto
{
    /// <summary>Gets or sets the ticket ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the reported item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item metadata.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets the reporting user.</summary>
    public ConnectUserDto Reporter { get; set; } = new();

    /// <summary>Gets or sets category (Audio, Subtitles, Video, WrongMatch, BrokenFile, Other).</summary>
    public string Category { get; set; } = "Other";

    /// <summary>Gets or sets the user's description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets status (Open, InProgress, Resolved, Dismissed).</summary>
    public string Status { get; set; } = "Open";

    /// <summary>Gets or sets optional admin resolution note.</summary>
    public string? AdminNote { get; set; }

    /// <summary>Gets or sets optional playback timestamp in ticks.</summary>
    public long? PositionTicks { get; set; }

    /// <summary>Gets or sets optional audio track label/index reported by client.</summary>
    public string? AudioTrack { get; set; }

    /// <summary>Gets or sets optional subtitle track label/index reported by client.</summary>
    public string? SubtitleTrack { get; set; }

    /// <summary>Gets or sets optional play method (DirectPlay, DirectStream, Transcode).</summary>
    public string? PlayMethod { get; set; }

    /// <summary>Gets or sets optional client/device description.</summary>
    public string? ClientInfo { get; set; }

    /// <summary>Gets or sets server-resolved media filename (visible to admins only).</summary>
    public string? ServerFileName { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets last update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Payload for <c>POST /SchildiConnect/Desk/Issues</c>.</summary>
public sealed class CreateIssueReportRequest
{
    /// <summary>Gets or sets the item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the issue category.</summary>
    public string Category { get; set; } = "Other";

    /// <summary>Gets or sets the user's description.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets optional playback timestamp in ticks.</summary>
    public long? PositionTicks { get; set; }

    /// <summary>Gets or sets optional audio track info.</summary>
    public string? AudioTrack { get; set; }

    /// <summary>Gets or sets optional subtitle track info.</summary>
    public string? SubtitleTrack { get; set; }

    /// <summary>Gets or sets optional play method.</summary>
    public string? PlayMethod { get; set; }

    /// <summary>Gets or sets optional client/device info.</summary>
    public string? ClientInfo { get; set; }
}

/// <summary>Admin payload for <c>PUT /SchildiConnect/Desk/Issues/{id}</c>.</summary>
public sealed class UpdateIssueReportRequest
{
    /// <summary>Gets or sets new ticket status (Open, InProgress, Resolved, Dismissed).</summary>
    public string Status { get; set; } = "Resolved";

    /// <summary>Gets or sets optional admin reply note.</summary>
    public string? AdminNote { get; set; }
}

/// <summary>Lightweight media request for servers without Seerr.</summary>
public sealed class MediaRequestDto
{
    /// <summary>Gets or sets the request ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the requesting user.</summary>
    public ConnectUserDto Requester { get; set; } = new();

    /// <summary>Gets or sets the requested title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets media type (Movie, Series, Music, Book).</summary>
    public string MediaType { get; set; } = "Movie";

    /// <summary>Gets or sets optional release year.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets optional TMDB ID for automatic ItemAdded matching.</summary>
    public string? TmdbId { get; set; }

    /// <summary>Gets or sets optional note from requester.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets status (Pending, Approved, Available, Declined).</summary>
    public string Status { get; set; } = "Pending";

    /// <summary>Gets or sets optional admin note.</summary>
    public string? AdminNote { get; set; }

    /// <summary>Gets or sets matched Jellyfin item ID once fulfilled.</summary>
    public Guid? FulfilledItemId { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Payload for <c>POST /SchildiConnect/Desk/Requests</c>.</summary>
public sealed class CreateMediaRequestRequest
{
    /// <summary>Gets or sets the title to request.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets media type (Movie, Series, Music, Book).</summary>
    public string MediaType { get; set; } = "Movie";

    /// <summary>Gets or sets optional release year.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets optional TMDB ID.</summary>
    public string? TmdbId { get; set; }

    /// <summary>Gets or sets optional note.</summary>
    public string? Note { get; set; }
}

/// <summary>Admin payload for <c>PUT /SchildiConnect/Desk/Requests/{id}</c>.</summary>
public sealed class UpdateMediaRequestRequest
{
    /// <summary>Gets or sets new status (Pending, Approved, Available, Declined).</summary>
    public string Status { get; set; } = "Approved";

    /// <summary>Gets or sets optional admin note.</summary>
    public string? AdminNote { get; set; }

    /// <summary>Gets or sets optional linked Jellyfin item ID.</summary>
    public Guid? FulfilledItemId { get; set; }
}

/// <summary>Admin announcement shown as a clean dismissible banner in Schildi.</summary>
public sealed class ServerAnnouncementDto
{
    /// <summary>Gets or sets announcement ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets body message.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Gets or sets severity (Info, Maintenance, New).</summary>
    public string Severity { get; set; } = "Info";

    /// <summary>Gets or sets authoring admin.</summary>
    public ConnectUserDto Author { get; set; } = new();

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets optional expiry time.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; set; }

    /// <summary>Gets or sets whether the calling user has dismissed this announcement.</summary>
    public bool IsDismissed { get; set; }
}

/// <summary>Admin payload for <c>POST /SchildiConnect/Desk/Announcements</c>.</summary>
public sealed class CreateAnnouncementRequest
{
    /// <summary>Gets or sets title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets body text.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Gets or sets severity (Info, Maintenance, New).</summary>
    public string Severity { get; set; } = "Info";

    /// <summary>Gets or sets optional lifetime in hours (null/0 = 7 days).</summary>
    public int? ExpiresInHours { get; set; }
}
