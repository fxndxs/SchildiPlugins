using Jellyfin.Plugin.SchildiWatchtime.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.SchildiWatchtime.Tests;

public sealed class JsonWatchtimeStoreTests : IDisposable
{
    private readonly TempDataPathProvider _tempPath = new();

    public void Dispose()
    {
        _tempPath.Dispose();
    }

    [Fact]
    public async Task PersistsDailyAndSessionsAcrossStoreRestarts()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var started = new DateTimeOffset(2026, 12, 6, 19, 0, 0, TimeSpan.Zero);

        using (var writer = new JsonWatchtimeStore(_tempPath, NullLogger<JsonWatchtimeStore>.Instance))
        {
            await writer.AddDailyDeltasAsync(
            [
                new DailyWatchtimeDelta(userId, new DateOnly(2026, 12, 6), "Movie", 1200, 1)
            ], CancellationToken.None);

            await writer.UpsertSessionAsync(new WatchtimeSessionRecord
            {
                Id = sessionId,
                UserId = userId,
                ItemId = Guid.NewGuid(),
                ItemName = "Dune",
                ItemType = "Movie",
                StartedAtUtc = started,
                EndedAtUtc = started.AddMinutes(20),
                ActiveSeconds = 1200
            }, CancellationToken.None);
        }

        using (var reader = new JsonWatchtimeStore(_tempPath, NullLogger<JsonWatchtimeStore>.Instance))
        {
            var buckets = await reader.GetDailyBucketsAsync(userId, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), CancellationToken.None);
            var bucket = Assert.Single(buckets);
            Assert.Equal(1200, bucket.Seconds);

            var sessions = await reader.GetSessionsAsync(userId, null, null, CancellationToken.None);
            var session = Assert.Single(sessions);
            Assert.Equal(sessionId, session.Id);
            Assert.Equal("Dune", session.ItemName);
        }
    }

    [Fact]
    public async Task ReplaceBackfill_IsIdempotent_DoesNotDoubleCountLiveDays_AndCanBeClearedSelectively()
    {
        var userId = Guid.NewGuid();
        using var store = new JsonWatchtimeStore(_tempPath, NullLogger<JsonWatchtimeStore>.Instance);

        // Live data on Dec 6
        await store.AddDailyDeltasAsync([new DailyWatchtimeDelta(userId, new DateOnly(2026, 12, 6), "Movie", 1500, 1)], CancellationToken.None);

        var backfill = new[]
        {
            new DailyWatchtimeDelta(userId, new DateOnly(2026, 12, 5), "Movie", 5400, 1),
            new DailyWatchtimeDelta(userId, new DateOnly(2026, 12, 6), "Movie", 5400, 1) // Must NOT stack onto live day!
        };

        await store.ReplaceBackfillAsync(backfill, CancellationToken.None);
        await store.ReplaceBackfillAsync(backfill, CancellationToken.None); // Re-run must be idempotent

        var buckets = await store.GetDailyBucketsAsync(userId, new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 6), CancellationToken.None);
        var dec5 = Assert.Single(buckets, b => b.Date == "2026-12-05");
        var dec6 = Assert.Single(buckets, b => b.Date == "2026-12-06");

        Assert.Equal(0, dec5.Seconds);
        Assert.Equal(5400, dec5.BackfillSeconds);
        Assert.Equal(1500, dec6.Seconds);
        Assert.Equal(0, dec6.BackfillSeconds);

        // Clear only backfill -> Dec 5 removed, Dec 6 live intact
        var (removedDaily, _) = await store.ClearUserHistoryAsync(userId, onlyBackfill: true, CancellationToken.None);
        Assert.Equal(1, removedDaily);

        var afterClear = await store.GetDailyBucketsAsync(userId, new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 6), CancellationToken.None);
        var remaining = Assert.Single(afterClear);
        Assert.Equal("2026-12-06", remaining.Date);
        Assert.Equal(1500, remaining.Seconds);
    }

    [Fact]
    public async Task PruneSessionsOlderThan_RemovesOldSessions_KeepsDailyAggregates()
    {
        var userId = Guid.NewGuid();
        using var store = new JsonWatchtimeStore(_tempPath, NullLogger<JsonWatchtimeStore>.Instance);

        await store.AddDailyDeltasAsync([new DailyWatchtimeDelta(userId, new DateOnly(2025, 1, 10), "Movie", 3600, 1)], CancellationToken.None);
        await store.UpsertSessionAsync(new WatchtimeSessionRecord
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ItemId = Guid.NewGuid(),
            ItemName = "Old Movie",
            ItemType = "Movie",
            StartedAtUtc = new DateTimeOffset(2025, 1, 10, 20, 0, 0, TimeSpan.Zero),
            EndedAtUtc = new DateTimeOffset(2025, 1, 10, 21, 0, 0, TimeSpan.Zero),
            ActiveSeconds = 3600
        }, CancellationToken.None);
        await store.UpsertSessionAsync(new WatchtimeSessionRecord
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ItemId = Guid.NewGuid(),
            ItemName = "Recent Movie",
            ItemType = "Movie",
            StartedAtUtc = new DateTimeOffset(2026, 12, 5, 20, 0, 0, TimeSpan.Zero),
            EndedAtUtc = new DateTimeOffset(2026, 12, 5, 21, 0, 0, TimeSpan.Zero),
            ActiveSeconds = 3600
        }, CancellationToken.None);

        var pruned = await store.PruneSessionsOlderThanAsync(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), CancellationToken.None);
        Assert.Equal(1, pruned);

        var remainingSessions = await store.GetSessionsAsync(userId, null, null, CancellationToken.None);
        Assert.Equal("Recent Movie", Assert.Single(remainingSessions).ItemName);

        var oldDaily = await store.GetDailyBucketsAsync(userId, new DateOnly(2025, 1, 1), new DateOnly(2025, 1, 31), CancellationToken.None);
        Assert.Equal(3600, Assert.Single(oldDaily).Seconds);
    }
}
