namespace Jellyfin.Plugin.SchildiStats.Models;

/// <summary>Capabilities and defaults exposed via <c>GET /SchildiStats/Info</c>.</summary>
public sealed class StatsPluginInfoDto
{
    /// <summary>Gets or sets the plugin display name.</summary>
    public string PluginName { get; set; } = "SchildiStats";

    /// <summary>Gets or sets the plugin version string.</summary>
    public string Version { get; set; } = "2.0.0";

    /// <summary>Gets or sets whether live playback tracking is active.</summary>
    public bool TrackingEnabled { get; set; }

    /// <summary>Gets or sets whether SchildiBooks reading sessions are enabled.</summary>
    public bool ReadingTimeEnabled { get; set; }

    /// <summary>Gets or sets whether Wrapped recaps are enabled.</summary>
    public bool WrappedEnabled { get; set; }

    /// <summary>Gets or sets whether opt-in server leaderboards are enabled.</summary>
    public bool LeaderboardEnabled { get; set; }

    /// <summary>Gets or sets whether daily user quotas are enabled.</summary>
    public bool QuotasEnabled { get; set; }

    /// <summary>Gets or sets whether users may override privacy settings.</summary>
    public bool AllowUserPrivacyOverrides { get; set; }

    /// <summary>Gets or sets maximum reportable span in days.</summary>
    public int MaxRangeDays { get; set; }

    /// <summary>Gets or sets whether additional co-watching users are credited.</summary>
    public bool TrackAdditionalUsers { get; set; }

    /// <summary>Gets or sets whether caller is a server administrator.</summary>
    public bool IsAdmin { get; set; }
}

/// <summary>Effective privacy settings for SchildiStats.</summary>
public sealed class StatsPreferencesDto
{
    /// <summary>Gets or sets whether playback &amp; reading time is tracked for this user.</summary>
    public bool TrackingEnabled { get; set; }

    /// <summary>Gets or sets whether this user opts into the server leaderboard.</summary>
    public bool ShowOnLeaderboard { get; set; }

    /// <summary>Gets or sets whether overrides are allowed by server policy.</summary>
    public bool CanOverride { get; set; }

    /// <summary>Gets or sets whether server defaults are currently used.</summary>
    public bool UsingServerDefaults { get; set; }
}

/// <summary>Payload for <c>PUT /SchildiStats/Preferences</c>.</summary>
public sealed class UpdateStatsPreferencesRequest
{
    /// <summary>Gets or sets tracking override (null = default).</summary>
    public bool? TrackingEnabled { get; set; }

    /// <summary>Gets or sets leaderboard opt-in override (null = false).</summary>
    public bool? ShowOnLeaderboard { get; set; }
}

/// <summary>Category breakdown in seconds.</summary>
public sealed class StatsBreakdownDto
{
    /// <summary>Gets or sets movie playback seconds.</summary>
    public long MovieSeconds { get; set; }

    /// <summary>Gets or sets series/episode playback seconds.</summary>
    public long SeriesSeconds { get; set; }

    /// <summary>Gets or sets music/audiobook playback seconds.</summary>
    public long AudioSeconds { get; set; }

    /// <summary>Gets or sets SchildiBooks e-book reading seconds.</summary>
    public long BookSeconds { get; set; }

    /// <summary>Gets or sets other playback seconds.</summary>
    public long OtherSeconds { get; set; }
}

/// <summary>Daily breakdown entry.</summary>
public sealed class StatsDailyDto
{
    /// <summary>Gets or sets ISO date string (yyyy-MM-dd).</summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>Gets or sets total active seconds for the day.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets movie seconds.</summary>
    public long MovieSeconds { get; set; }

    /// <summary>Gets or sets series seconds.</summary>
    public long SeriesSeconds { get; set; }

    /// <summary>Gets or sets audio seconds.</summary>
    public long AudioSeconds { get; set; }

    /// <summary>Gets or sets e-book reading seconds.</summary>
    public long BookSeconds { get; set; }

    /// <summary>Gets or sets other seconds.</summary>
    public long OtherSeconds { get; set; }
}

/// <summary>Screen-time report returned by <c>GET /SchildiStats/Report</c>.</summary>
public sealed class StatsReportDto
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets inclusive start date (yyyy-MM-dd).</summary>
    public string FromDate { get; set; } = string.Empty;

    /// <summary>Gets or sets inclusive end date (yyyy-MM-dd).</summary>
    public string ToDate { get; set; } = string.Empty;

    /// <summary>Gets or sets number of days covered.</summary>
    public int Days { get; set; }

    /// <summary>Gets or sets total active seconds.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets average active seconds per day.</summary>
    public long AverageSecondsPerDay { get; set; }

    /// <summary>Gets or sets active day count.</summary>
    public int ActiveDays { get; set; }

    /// <summary>Gets or sets total session count.</summary>
    public int SessionCount { get; set; }

    /// <summary>Gets or sets current consecutive active day streak.</summary>
    public int CurrentStreakDays { get; set; }

    /// <summary>Gets or sets category breakdown.</summary>
    public StatsBreakdownDto Breakdown { get; set; } = new();

    /// <summary>Gets or sets daily series ordered chronologically.</summary>
    public IReadOnlyList<StatsDailyDto> Daily { get; set; } = [];
}

/// <summary>Most watched/read item summary.</summary>
public sealed class TopItemDto
{
    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets display name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets item type.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets optional series name.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets optional series ID.</summary>
    public Guid? SeriesId { get; set; }

    /// <summary>Gets or sets an optional second line (artist of a song or album in Wrapped).</summary>
    public string? Subtitle { get; set; }

    /// <summary>Gets or sets total seconds spent.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets total session count.</summary>
    public int SessionCount { get; set; }

    /// <summary>Gets or sets full viewings of a movie (its rank) or episodes watched of a series (shown only; series rank by time); null otherwise.</summary>
    public int? Plays { get; set; }
}

/// <summary>Recent playback or reading session history row.</summary>
public sealed class StatsHistoryEntryDto
{
    /// <summary>Gets or sets session ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item display name.</summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>Gets or sets item type.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets optional series name.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets active seconds.</summary>
    public long ActiveSeconds { get; set; }

    /// <summary>Gets or sets session start UTC.</summary>
    public DateTimeOffset StartedAtUtc { get; set; }

    /// <summary>Gets or sets session end UTC.</summary>
    public DateTimeOffset EndedAtUtc { get; set; }

    /// <summary>Gets or sets client app name.</summary>
    public string? ClientName { get; set; }
}

/// <summary>Service outcome status.</summary>
public enum StatsOperationStatus
{
    /// <summary>Succeeded.</summary>
    Ok,

    /// <summary>Invalid parameters.</summary>
    BadRequest,

    /// <summary>Permission denied or feature disabled.</summary>
    Forbidden,

    /// <summary>Target not found.</summary>
    NotFound
}

/// <summary>Typed service result.</summary>
public sealed class StatsOperationResult<T>
{
    private StatsOperationResult(StatsOperationStatus status, T? value, string? error)
    {
        Status = status;
        Value = value;
        Error = error;
    }

    /// <summary>Gets status.</summary>
    public StatsOperationStatus Status { get; }

    /// <summary>Gets value.</summary>
    public T? Value { get; }

    /// <summary>Gets error text.</summary>
    public string? Error { get; }

    /// <summary>Creates OK result.</summary>
    public static StatsOperationResult<T> Ok(T value) => new(StatsOperationStatus.Ok, value, null);

    /// <summary>Creates 400 BadRequest result.</summary>
    public static StatsOperationResult<T> BadRequest(string error) => new(StatsOperationStatus.BadRequest, default, error);

    /// <summary>Creates 403 Forbidden result.</summary>
    public static StatsOperationResult<T> Forbidden(string error) => new(StatsOperationStatus.Forbidden, default, error);

    /// <summary>Creates 404 NotFound result.</summary>
    public static StatsOperationResult<T> NotFound(string error) => new(StatsOperationStatus.NotFound, default, error);
}

/// <summary>Result of the one-time import from the Playback Reporting plugin.</summary>
public sealed class PlaybackReportingImportResultDto
{
    /// <summary>Gets or sets the number of rows found in the Playback Reporting database.</summary>
    public int Rows { get; set; }

    /// <summary>Gets or sets the number of sessions newly taken over.</summary>
    public int Imported { get; set; }

    /// <summary>Gets or sets the number of titles left out as ticked off by hand (estimate only).</summary>
    public int MarkedByHand { get; set; }

    /// <summary>Gets or sets an error message when nothing could be read.</summary>
    public string? Error { get; set; }
}
