namespace Jellyfin.Plugin.SchildiWatchtime.Storage;

/// <summary>
/// Persistence abstraction for daily watch time aggregates and detailed playback sessions.
/// </summary>
public interface IWatchtimeStore
{
    /// <summary>
    /// Applies one or more incremental live deltas to the yearly daily-aggregate files.
    /// </summary>
    /// <param name="deltas">Daily watch time deltas to apply.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the asynchronous save operation.</returns>
    Task AddDailyDeltasAsync(IReadOnlyCollection<DailyWatchtimeDelta> deltas, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts or updates a playback session record in its monthly partition file.
    /// </summary>
    /// <param name="session">Session record to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the asynchronous save operation.</returns>
    Task UpsertSessionAsync(WatchtimeSessionRecord session, CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves all daily aggregate buckets for a user within an inclusive UTC date range.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="fromUtcDate">Inclusive start date (UTC).</param>
    /// <param name="toUtcDate">Inclusive end date (UTC).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching daily bucket records.</returns>
    Task<IReadOnlyList<DailyWatchtimeBucketRecord>> GetDailyBucketsAsync(
        Guid userId,
        DateOnly fromUtcDate,
        DateOnly toUtcDate,
        CancellationToken cancellationToken);

    /// <summary>
    /// Retrieves detailed session records for a user overlapping an inclusive UTC timestamp window.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="fromUtc">Optional inclusive lower bound (sessions ending at or after this instant).</param>
    /// <param name="toUtc">Optional inclusive upper bound (sessions starting at or before this instant).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching session records sorted newest first.</returns>
    Task<IReadOnlyList<WatchtimeSessionRecord>> GetSessionsAsync(
        Guid userId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Atomically replaces all <c>NativeBackfill</c> entries across daily buckets (without modifying live data).
    /// Days that already contain live watch time for the same user and item type are left untouched to prevent double counting.
    /// </summary>
    /// <param name="backfillDeltas">Backfilled daily entries to store.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of daily buckets populated with backfill seconds.</returns>
    Task<int> ReplaceBackfillAsync(
        IReadOnlyCollection<DailyWatchtimeDelta> backfillDeltas,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes watch time records for a single user.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="onlyBackfill">When true, removes only backfilled values and preserves live watch time.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Counts of removed/updated daily buckets and removed sessions.</returns>
    Task<(int RemovedDailyEntries, int RemovedSessions)> ClearUserHistoryAsync(
        Guid userId,
        bool onlyBackfill,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes detailed session records older than <paramref name="cutoffUtc"/> while keeping daily aggregates intact.
    /// </summary>
    /// <param name="cutoffUtc">Sessions ending strictly before this instant are pruned.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of pruned session records.</returns>
    Task<int> PruneSessionsOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken);
}
