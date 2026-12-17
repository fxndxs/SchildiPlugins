namespace Jellyfin.Plugin.SchildiStats.Storage;

/// <summary>In-memory unflushed watchtime delta for an active playback session.</summary>
public readonly record struct DailyWatchtimeDelta(
    Guid UserId,
    DateOnly UtcDate,
    string ItemType,
    long AddedSeconds,
    int AddedSessionCount);

/// <summary>Aggregated daily bucket keyed by UserId + Date + ItemType.</summary>
public sealed class DailyBucketRecord
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets UTC date string (yyyy-MM-dd).</summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>Gets or sets item type (Movie, Episode, Audio, AudioBook, Book, Other).</summary>
    public string ItemType { get; set; } = "Other";

    /// <summary>Gets or sets total tracked seconds.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets session count.</summary>
    public int SessionCount { get; set; }
}

/// <summary>Individual completed playback or reading session record.</summary>
public sealed class StatsSessionRecord
{
    /// <summary>Client name that marks a session estimated from Jellyfin's watched status.</summary>
    public const string EstimatedClientName = "Estimated from Jellyfin";

    /// <summary>Gets or sets session ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item display name snapshot.</summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>Gets or sets item type.</summary>
    public string ItemType { get; set; } = "Other";

    /// <summary>Gets or sets optional series ID.</summary>
    public Guid? SeriesId { get; set; }

    /// <summary>Gets or sets optional series name.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets genres snapshot for fast Wrapped reporting.</summary>
    public List<string> Genres { get; set; } = [];

    /// <summary>Gets or sets active seconds.</summary>
    public long ActiveSeconds { get; set; }

    /// <summary>Gets or sets session start UTC.</summary>
    public DateTimeOffset StartedAtUtc { get; set; }

    /// <summary>Gets or sets session end UTC.</summary>
    public DateTimeOffset EndedAtUtc { get; set; }

    /// <summary>Gets or sets client app name.</summary>
    public string? ClientName { get; set; }

    /// <summary>Gets or sets whether this record originated from native UserData backfill.</summary>
    public bool IsBackfilled { get; set; }

    /// <summary>Gets or sets whether playback stopped at the end (Jellyfin's played-to-completion); false for imported history.</summary>
    public bool ReachedEnd { get; set; }
}

/// <summary>Per-user privacy overrides for SchildiStats.</summary>
public sealed class UserStatsPreferencesRecord
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets explicit tracking override.</summary>
    public bool? TrackingEnabled { get; set; }

    /// <summary>Gets or sets explicit leaderboard opt-in override.</summary>
    public bool? ShowOnLeaderboard { get; set; }
}

/// <summary>Per-user daily time quota and same-day bonus grant.</summary>
public sealed class UserQuotaRecord
{
    /// <summary>Gets or sets target user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets daily limit in minutes (0 = disabled).</summary>
    public int DailyLimitMinutes { get; set; }

    /// <summary>Gets or sets UTC date (yyyy-MM-dd) for which BonusMinutes applies.</summary>
    public string? BonusDate { get; set; }

    /// <summary>Gets or sets bonus minutes granted on BonusDate.</summary>
    public int BonusMinutes { get; set; }
}
