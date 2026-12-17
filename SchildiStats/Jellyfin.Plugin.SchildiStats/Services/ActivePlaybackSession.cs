using Jellyfin.Plugin.SchildiStats.Storage;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>
/// Pure in-memory state machine for a single active playback session: handles pause/resume,
/// midnight UTC boundary splitting, and periodic delta flushing without double-counting.
/// </summary>
internal sealed class ActivePlaybackSession
{
    public ActivePlaybackSession(
        Guid userId,
        Guid itemId,
        string itemName,
        string itemType,
        Guid? seriesId,
        string? seriesName,
        List<string> genres,
        string? clientName,
        DateTimeOffset startedAtUtc,
        bool isPaused)
    {
        UserId = userId;
        ItemId = itemId;
        ItemName = itemName;
        ItemType = itemType;
        SeriesId = seriesId;
        SeriesName = seriesName;
        Genres = genres;
        ClientName = clientName;
        StartedAtUtc = startedAtUtc;
        LastEventUtc = startedAtUtc;
        IsPaused = isPaused;
    }

    public Guid UserId { get; }
    public Guid ItemId { get; }
    public string ItemName { get; }
    public string ItemType { get; }
    public Guid? SeriesId { get; }
    public string? SeriesName { get; }
    public List<string> Genres { get; }
    public string? ClientName { get; }
    public DateTimeOffset StartedAtUtc { get; }
    public DateTimeOffset LastEventUtc { get; private set; }
    public bool IsPaused { get; private set; }
    public long TotalActiveSeconds { get; private set; }
    public bool HasFlushedSessionCount { get; private set; }
    public Dictionary<DateOnly, long> PendingDailySeconds { get; } = [];

    public long PendingTotalSeconds => PendingDailySeconds.Values.Sum();

    public void Advance(DateTimeOffset nowUtc, bool isPaused, TimeSpan maxStep)
    {
        if (nowUtc < LastEventUtc) nowUtc = LastEventUtc;

        if (!IsPaused)
        {
            var delta = nowUtc - LastEventUtc;
            if (delta > maxStep) delta = maxStep;
            AccumulateAcrossMidnight(LastEventUtc, LastEventUtc + delta);
        }

        LastEventUtc = nowUtc;
        IsPaused = isPaused;
    }

    public IReadOnlyList<DailyWatchtimeDelta> TakeFlushDeltas(int minSeconds)
    {
        if (TotalActiveSeconds < minSeconds) return [];

        var deltas = new List<DailyWatchtimeDelta>();
        var includeSession = !HasFlushedSessionCount;
        var startDay = DateOnly.FromDateTime(StartedAtUtc.UtcDateTime);

        foreach (var kvp in PendingDailySeconds)
        {
            if (kvp.Value <= 0) continue;
            var sInc = includeSession && kvp.Key == startDay ? 1 : 0;
            if (sInc > 0) includeSession = false;
            deltas.Add(new DailyWatchtimeDelta(UserId, kvp.Key, ItemType, kvp.Value, sInc));
        }

        if (includeSession)
        {
            deltas.Add(new DailyWatchtimeDelta(UserId, startDay, ItemType, 0, 1));
        }

        PendingDailySeconds.Clear();
        HasFlushedSessionCount = true;
        return deltas;
    }

    public IReadOnlyList<DailyWatchtimeDelta> PeekUnflushedDeltas(int minSeconds)
    {
        if (TotalActiveSeconds < minSeconds) return [];

        var deltas = new List<DailyWatchtimeDelta>();
        var includeSession = !HasFlushedSessionCount;
        var startDay = DateOnly.FromDateTime(StartedAtUtc.UtcDateTime);

        foreach (var kvp in PendingDailySeconds)
        {
            if (kvp.Value <= 0) continue;
            var sInc = includeSession && kvp.Key == startDay ? 1 : 0;
            if (sInc > 0) includeSession = false;
            deltas.Add(new DailyWatchtimeDelta(UserId, kvp.Key, ItemType, kvp.Value, sInc));
        }

        if (includeSession)
        {
            deltas.Add(new DailyWatchtimeDelta(UserId, startDay, ItemType, 0, 1));
        }

        return deltas;
    }

    public StatsSessionRecord ToCompletedRecord(DateTimeOffset endedAtUtc, bool reachedEnd) => new()
    {
        Id = Guid.NewGuid(),
        UserId = UserId,
        ItemId = ItemId,
        ItemName = ItemName,
        ItemType = ItemType,
        SeriesId = SeriesId,
        SeriesName = SeriesName,
        Genres = Genres,
        ActiveSeconds = TotalActiveSeconds,
        StartedAtUtc = StartedAtUtc,
        EndedAtUtc = endedAtUtc,
        ClientName = ClientName,
        ReachedEnd = reachedEnd
    };

    private void AccumulateAcrossMidnight(DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        var cursor = fromUtc;
        while (cursor < toUtc)
        {
            var day = DateOnly.FromDateTime(cursor.UtcDateTime);
            var nextMidnight = new DateTimeOffset(day.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var segmentEnd = toUtc < nextMidnight ? toUtc : nextMidnight;
            var sec = (long)Math.Round((segmentEnd - cursor).TotalSeconds);
            if (sec > 0)
            {
                PendingDailySeconds[day] = PendingDailySeconds.GetValueOrDefault(day) + sec;
                TotalActiveSeconds += sec;
            }

            cursor = segmentEnd;
        }
    }
}
