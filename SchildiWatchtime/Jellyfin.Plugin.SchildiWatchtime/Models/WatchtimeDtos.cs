namespace Jellyfin.Plugin.SchildiWatchtime.Models;

/// <summary>
/// Plugin capability and version metadata returned for client auto-discovery.
/// </summary>
public sealed class WatchtimePluginInfoDto
{
    /// <summary>
    /// Gets or sets the plugin name.
    /// </summary>
    public string PluginName { get; set; } = "SchildiWatchtime";

    /// <summary>
    /// Gets or sets the plugin version string.
    /// </summary>
    public string Version { get; set; } = "1.0.0";

    /// <summary>
    /// Gets or sets a value indicating whether live tracking is currently enabled on the server.
    /// </summary>
    public bool TrackingEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether users may override tracking for their own account.
    /// </summary>
    public bool AllowUserPrivacyOverrides { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of days accepted by report queries.
    /// </summary>
    public int MaxRangeDays { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether additional users in shared sessions are tracked.
    /// </summary>
    public bool TrackAdditionalUsers { get; set; }
}

/// <summary>
/// Category breakdown of total watch time across media types.
/// </summary>
public sealed class WatchtimeBreakdownDto
{
    /// <summary>
    /// Gets or sets total seconds spent watching movies (<c>Movie</c>).
    /// </summary>
    public long MovieSeconds { get; set; }

    /// <summary>
    /// Gets or sets total seconds spent watching TV episodes (<c>Episode</c>).
    /// </summary>
    public long SeriesSeconds { get; set; }

    /// <summary>
    /// Gets or sets total seconds spent listening to audio or audiobooks (<c>Audio</c>, <c>AudioBook</c>).
    /// </summary>
    public long AudioSeconds { get; set; }

    /// <summary>
    /// Gets or sets total seconds spent on all remaining item types (e.g. Live TV, MusicVideo, Video).
    /// </summary>
    public long OtherSeconds { get; set; }
}

/// <summary>
/// Watch time totals for a single calendar day.
/// </summary>
public sealed class WatchtimeDailyEntryDto
{
    /// <summary>
    /// Gets or sets the calendar date in <c>yyyy-MM-dd</c> format.
    /// </summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets total active playback seconds on this day.
    /// </summary>
    public long TotalSeconds { get; set; }

    /// <summary>
    /// Gets or sets movie playback seconds on this day.
    /// </summary>
    public long MovieSeconds { get; set; }

    /// <summary>
    /// Gets or sets TV episode playback seconds on this day.
    /// </summary>
    public long SeriesSeconds { get; set; }

    /// <summary>
    /// Gets or sets audio and audiobook playback seconds on this day.
    /// </summary>
    public long AudioSeconds { get; set; }

    /// <summary>
    /// Gets or sets other media playback seconds on this day.
    /// </summary>
    public long OtherSeconds { get; set; }
}

/// <summary>
/// Complete screen time report for one Jellyfin user across a date range.
/// </summary>
public sealed class WatchtimeReportDto
{
    /// <summary>
    /// Gets or sets the Jellyfin user ID this report belongs to.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin username.
    /// </summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the user's profile image tag, if available.
    /// </summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>
    /// Gets or sets the first included calendar date (<c>yyyy-MM-dd</c>).
    /// </summary>
    public string FromDate { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the last included calendar date (<c>yyyy-MM-dd</c>).
    /// </summary>
    public string ToDate { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the number of calendar days covered by the report.
    /// </summary>
    public int Days { get; set; }

    /// <summary>
    /// Gets or sets the time zone identifier or fixed offset label used to group days.
    /// </summary>
    public string TimeZone { get; set; } = "UTC";

    /// <summary>
    /// Gets or sets total active playback seconds across the range.
    /// </summary>
    public long TotalSeconds { get; set; }

    /// <summary>
    /// Gets or sets average active playback seconds per calendar day in the range.
    /// </summary>
    public long AverageSecondsPerDay { get; set; }

    /// <summary>
    /// Gets or sets the count of days in the range with at least one recorded second.
    /// </summary>
    public int ActiveDays { get; set; }

    /// <summary>
    /// Gets or sets the count of recorded playback sessions across the range.
    /// </summary>
    public int SessionCount { get; set; }

    /// <summary>
    /// Gets or sets the high-level media category breakdown.
    /// </summary>
    public WatchtimeBreakdownDto Breakdown { get; set; } = new();

    /// <summary>
    /// Gets or sets watch time totals broken down by native Jellyfin <c>BaseItemKind</c>.
    /// </summary>
    public IReadOnlyDictionary<string, long> ByItemType { get; set; } = new Dictionary<string, long>();

    /// <summary>
    /// Gets or sets sorted native <c>BaseItemKind</c> names recorded for this user in the range.
    /// </summary>
    public IReadOnlyList<string> AvailableItemTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets gapless daily watch time entries ordered ascending by date.
    /// </summary>
    public IReadOnlyList<WatchtimeDailyEntryDto> Daily { get; set; } = [];
}

/// <summary>
/// A top-watched media item (or rolled-up series/album) in a date range.
/// </summary>
public sealed class WatchtimeTopItemDto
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
    /// Gets or sets the native Jellyfin <c>BaseItemKind</c> string.
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the production year, if available.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets the parent series ID when applicable.
    /// </summary>
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or sets the parent series name when applicable.
    /// </summary>
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets total watched seconds in the requested period.
    /// </summary>
    public long TotalSeconds { get; set; }

    /// <summary>
    /// Gets or sets total watched hours rounded to two decimals.
    /// </summary>
    public double TotalHours { get; set; }

    /// <summary>
    /// Gets or sets the number of sessions contributing to this item.
    /// </summary>
    public int SessionCount { get; set; }

    /// <summary>
    /// Gets or sets the timestamp of the most recent playback in UTC.
    /// </summary>
    public DateTimeOffset LastWatchedAtUtc { get; set; }
}

/// <summary>
/// Detailed record of a single playback session returned by the history endpoint.
/// </summary>
public sealed class WatchtimeHistoryEntryDto
{
    /// <summary>
    /// Gets or sets the unique session record ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the item display name.
    /// </summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the native Jellyfin <c>BaseItemKind</c> string.
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the production year, if available.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets the parent series ID, if this item is an episode.
    /// </summary>
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or sets the parent series name, if this item is an episode.
    /// </summary>
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets the parent album ID, if this item is an audio track.
    /// </summary>
    public Guid? AlbumId { get; set; }

    /// <summary>
    /// Gets or sets the parent album name, if this item is an audio track.
    /// </summary>
    public string? AlbumName { get; set; }

    /// <summary>
    /// Gets or sets when playback started in UTC.
    /// </summary>
    public DateTimeOffset StartedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets when playback ended in UTC.
    /// </summary>
    public DateTimeOffset EndedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets active (unpaused) playback seconds recorded during this session.
    /// </summary>
    public int ActiveSeconds { get; set; }

    /// <summary>
    /// Gets or sets the client application name (e.g. Schildi, Jellyfin Web).
    /// </summary>
    public string? ClientName { get; set; }

    /// <summary>
    /// Gets or sets the playback device name.
    /// </summary>
    public string? DeviceName { get; set; }

    /// <summary>
    /// Gets or sets the native Jellyfin <c>PlayMethod</c> (DirectPlay, DirectStream, Transcode).
    /// </summary>
    public string? PlayMethod { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the item was played to completion.
    /// </summary>
    public bool Completed { get; set; }

    /// <summary>
    /// Gets or sets the origin of this entry (<c>Live</c> or <c>NativeBackfill</c>).
    /// </summary>
    public string Source { get; set; } = "Live";
}

/// <summary>
/// Paginated playback history response following Jellyfin's <c>Items</c> + <c>TotalRecordCount</c> shape.
/// </summary>
public sealed class WatchtimeHistoryResponseDto
{
    /// <summary>
    /// Gets or sets the page of history items.
    /// </summary>
    public IReadOnlyList<WatchtimeHistoryEntryDto> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets the total number of matching visible history entries before pagination.
    /// </summary>
    public int TotalRecordCount { get; set; }
}

/// <summary>
/// Effective watch time privacy preferences for the requesting Jellyfin user.
/// </summary>
public sealed class UserWatchtimePreferencesDto
{
    /// <summary>
    /// Gets or sets a value indicating whether watch time tracking is currently active for this user.
    /// </summary>
    public bool TrackingEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the server allows the user to modify this setting.
    /// </summary>
    public bool CanOverride { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the user currently uses the server default without a custom override.
    /// </summary>
    public bool UsingServerDefaults { get; set; }
}

/// <summary>
/// Request payload to update the requesting user's watch time tracking preference.
/// Set <see cref="TrackingEnabled"/> to <c>null</c> to revert to the server default.
/// </summary>
public sealed class UpdateUserWatchtimePreferencesRequestDto
{
    /// <summary>
    /// Gets or sets whether watch time tracking is enabled for this user, or <c>null</c> for the server default.
    /// </summary>
    public bool? TrackingEnabled { get; set; }
}

/// <summary>
/// Result returned after deleting watch time history for a user.
/// </summary>
public sealed class WatchtimeClearResultDto
{
    /// <summary>
    /// Gets or sets the number of daily aggregate buckets removed or updated.
    /// </summary>
    public int RemovedDailyEntries { get; set; }

    /// <summary>
    /// Gets or sets the number of session records removed.
    /// </summary>
    public int RemovedSessions { get; set; }
}
