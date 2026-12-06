namespace Jellyfin.Plugin.SchildiWatchtime.Storage;

/// <summary>
/// Well-known origin labels for recorded watch time.
/// </summary>
public static class WatchtimeSources
{
    /// <summary>
    /// Recorded live from Jellyfin's native <c>ISessionManager</c> events.
    /// </summary>
    public const string Live = "Live";

    /// <summary>
    /// Imported from Jellyfin's native <c>UserData</c> (<c>LastPlayedDate</c>, <c>RunTimeTicks</c>).
    /// </summary>
    public const string NativeBackfill = "NativeBackfill";
}

/// <summary>
/// Aggregated watch time totals for one user, UTC calendar day, and native <c>BaseItemKind</c>.
/// Stored partitioned by year in <c>daily-YYYY.json</c>.
/// </summary>
public sealed class DailyWatchtimeBucketRecord
{
    /// <summary>
    /// Gets or sets the Jellyfin user ID.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the UTC calendar date in <c>yyyy-MM-dd</c> format.
    /// </summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the native Jellyfin <c>BaseItemKind</c> name (e.g. Movie, Episode, Audio).
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets live-tracked active playback seconds.
    /// </summary>
    public long Seconds { get; set; }

    /// <summary>
    /// Gets or sets optional backfilled playback seconds derived from native Jellyfin <c>UserData</c>.
    /// Stored separately so live data is never overwritten and backfill runs remain idempotent.
    /// </summary>
    public long BackfillSeconds { get; set; }

    /// <summary>
    /// Gets or sets the number of live sessions started on this day for this item type.
    /// </summary>
    public int SessionCount { get; set; }

    /// <summary>
    /// Gets or sets the number of backfilled items counted on this day for this item type.
    /// </summary>
    public int BackfillSessionCount { get; set; }

    /// <summary>
    /// Gets the effective total seconds for this bucket (live seconds plus backfill seconds).
    /// </summary>
    public long EffectiveSeconds => Seconds + BackfillSeconds;

    /// <summary>
    /// Gets the effective total session count for this bucket.
    /// </summary>
    public int EffectiveSessionCount => SessionCount + BackfillSessionCount;

    /// <summary>
    /// Creates a deep copy of this record.
    /// </summary>
    /// <returns>Cloned bucket record.</returns>
    public DailyWatchtimeBucketRecord Clone() => new()
    {
        UserId = UserId,
        Date = Date,
        ItemType = ItemType,
        Seconds = Seconds,
        BackfillSeconds = BackfillSeconds,
        SessionCount = SessionCount,
        BackfillSessionCount = BackfillSessionCount
    };
}

/// <summary>
/// Compact delta added to a daily bucket when flushing live playback progress.
/// </summary>
public readonly record struct DailyWatchtimeDelta(
    Guid UserId,
    DateOnly UtcDate,
    string ItemType,
    int AddedSeconds,
    int AddedSessionCount);

/// <summary>
/// Persisted record of a single playback session.
/// Stored partitioned by month in <c>sessions-YYYY-MM.json</c>.
/// </summary>
public sealed class WatchtimeSessionRecord
{
    /// <summary>
    /// Gets or sets the unique session record ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin user ID.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the item name snapshot at playback time (fallback if item is later removed).
    /// </summary>
    public string ItemName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the native Jellyfin <c>BaseItemKind</c> name.
    /// </summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the parent series ID for episodes, if known.
    /// </summary>
    public Guid? SeriesId { get; set; }

    /// <summary>
    /// Gets or sets the parent series name snapshot, if known.
    /// </summary>
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets the parent album ID for audio tracks, if known.
    /// </summary>
    public Guid? AlbumId { get; set; }

    /// <summary>
    /// Gets or sets the parent album name snapshot, if known.
    /// </summary>
    public string? AlbumName { get; set; }

    /// <summary>
    /// Gets or sets the session start time in UTC.
    /// </summary>
    public DateTimeOffset StartedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the session end/last-update time in UTC.
    /// </summary>
    public DateTimeOffset EndedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets total active (unpaused) playback seconds recorded for this session.
    /// </summary>
    public int ActiveSeconds { get; set; }

    /// <summary>
    /// Gets or sets the client name reported by Jellyfin.
    /// </summary>
    public string? ClientName { get; set; }

    /// <summary>
    /// Gets or sets the device name reported by Jellyfin.
    /// </summary>
    public string? DeviceName { get; set; }

    /// <summary>
    /// Gets or sets the native Jellyfin <c>PlayMethod</c> string.
    /// </summary>
    public string? PlayMethod { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the item was played to completion.
    /// </summary>
    public bool Completed { get; set; }

    /// <summary>
    /// Gets or sets the origin label (<see cref="WatchtimeSources.Live"/> or <see cref="WatchtimeSources.NativeBackfill"/>).
    /// </summary>
    public string Source { get; set; } = WatchtimeSources.Live;

    /// <summary>
    /// Creates a deep copy of this record.
    /// </summary>
    /// <returns>Cloned session record.</returns>
    public WatchtimeSessionRecord Clone() => new()
    {
        Id = Id,
        UserId = UserId,
        ItemId = ItemId,
        ItemName = ItemName,
        ItemType = ItemType,
        SeriesId = SeriesId,
        SeriesName = SeriesName,
        AlbumId = AlbumId,
        AlbumName = AlbumName,
        StartedAtUtc = StartedAtUtc,
        EndedAtUtc = EndedAtUtc,
        ActiveSeconds = ActiveSeconds,
        ClientName = ClientName,
        DeviceName = DeviceName,
        PlayMethod = PlayMethod,
        Completed = Completed,
        Source = Source
    };
}
