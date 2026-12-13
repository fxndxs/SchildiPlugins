namespace Jellyfin.Plugin.SchildiStats.Storage;

/// <summary>Persistence for daily watchtime/reading buckets, detailed sessions, and preferences.</summary>
public interface IStatsStore
{
    /// <summary>Applies incremental daily deltas from active or completed sessions.</summary>
    Task ApplyDeltasAsync(IReadOnlyList<DailyWatchtimeDelta> deltas, CancellationToken ct);

    /// <summary>Records a completed playback or reading session (also updating daily buckets if requested).</summary>
    Task AddSessionAsync(StatsSessionRecord session, bool alsoAddDailyDelta, CancellationToken ct);

    /// <summary>Gets daily buckets for a user (or all users when null) within date bounds.</summary>
    Task<IReadOnlyList<DailyBucketRecord>> GetDailyBucketsAsync(Guid? userId, DateOnly from, DateOnly to, CancellationToken ct);

    /// <summary>Gets detailed sessions for a user (or all users when null) within UTC bounds.</summary>
    Task<IReadOnlyList<StatsSessionRecord>> GetSessionsAsync(Guid? userId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);

    /// <summary>Gets all user privacy preference overrides.</summary>
    Task<IReadOnlyDictionary<Guid, UserStatsPreferencesRecord>> GetAllPreferencesAsync(CancellationToken ct);

    /// <summary>Saves user privacy preference overrides.</summary>
    Task SavePreferencesAsync(UserStatsPreferencesRecord record, CancellationToken ct);

    /// <summary>Prunes detailed session history older than retention cutoff.</summary>
    Task<int> PruneSessionsAsync(DateTimeOffset cutoffUtc, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IStatsStore"/>.</summary>
public sealed class JsonStatsStore : IStatsStore, IDisposable
{
    private readonly AtomicJsonFile<StatsFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonStatsStore"/>.</summary>
    public JsonStatsStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<StatsFileState>(pathProvider, "stats.json");
    }

    /// <inheritdoc />
    public Task ApplyDeltasAsync(IReadOnlyList<DailyWatchtimeDelta> deltas, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var dirty = false;
            foreach (var d in deltas)
            {
                if (d.AddedSeconds <= 0 && d.AddedSessionCount <= 0) continue;
                UpsertBucket(s, d.UserId, d.UtcDate.ToString("yyyy-MM-dd"), d.ItemType, d.AddedSeconds, d.AddedSessionCount);
                dirty = true;
            }

            return (true, dirty);
        }, ct);

    /// <inheritdoc />
    public Task AddSessionAsync(StatsSessionRecord session, bool alsoAddDailyDelta, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Sessions.Add(session);
            if (alsoAddDailyDelta && session.ActiveSeconds > 0)
            {
                var dateKey = DateOnly.FromDateTime(session.EndedAtUtc.UtcDateTime).ToString("yyyy-MM-dd");
                UpsertBucket(s, session.UserId, dateKey, session.ItemType, session.ActiveSeconds, 1);
            }

            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<DailyBucketRecord>> GetDailyBucketsAsync(Guid? userId, DateOnly from, DateOnly to, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<DailyBucketRecord>>(s =>
        {
            var fromKey = from.ToString("yyyy-MM-dd");
            var toKey = to.ToString("yyyy-MM-dd");
            return s.DailyBuckets
                .Where(b => (!userId.HasValue || b.UserId == userId.Value)
                    && string.CompareOrdinal(b.Date, fromKey) >= 0
                    && string.CompareOrdinal(b.Date, toKey) <= 0)
                .ToList();
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<StatsSessionRecord>> GetSessionsAsync(Guid? userId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<StatsSessionRecord>>(s =>
            s.Sessions
                .Where(x => (!userId.HasValue || x.UserId == userId.Value)
                    && x.EndedAtUtc >= fromUtc
                    && x.StartedAtUtc <= toUtc)
                .OrderByDescending(x => x.EndedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, UserStatsPreferencesRecord>> GetAllPreferencesAsync(CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyDictionary<Guid, UserStatsPreferencesRecord>>(
            s => s.Preferences.ToDictionary(p => p.UserId), ct);

    /// <inheritdoc />
    public Task SavePreferencesAsync(UserStatsPreferencesRecord record, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Preferences.RemoveAll(p => p.UserId == record.UserId);
            s.Preferences.Add(record);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<int> PruneSessionsAsync(DateTimeOffset cutoffUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Sessions.RemoveAll(x => x.EndedAtUtc < cutoffUtc);
            return (removed, removed > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private static void UpsertBucket(StatsFileState s, Guid userId, string dateKey, string itemType, long seconds, int sessions)
    {
        var bucket = s.DailyBuckets.FirstOrDefault(b =>
            b.UserId == userId && b.Date == dateKey && string.Equals(b.ItemType, itemType, StringComparison.OrdinalIgnoreCase));
        if (bucket is null)
        {
            s.DailyBuckets.Add(new DailyBucketRecord
            {
                UserId = userId,
                Date = dateKey,
                ItemType = itemType,
                TotalSeconds = seconds,
                SessionCount = sessions
            });
        }
        else
        {
            bucket.TotalSeconds += seconds;
            bucket.SessionCount += sessions;
        }
    }

    private sealed class StatsFileState
    {
        public List<DailyBucketRecord> DailyBuckets { get; set; } = [];
        public List<StatsSessionRecord> Sessions { get; set; } = [];
        public List<UserStatsPreferencesRecord> Preferences { get; set; } = [];
    }
}
