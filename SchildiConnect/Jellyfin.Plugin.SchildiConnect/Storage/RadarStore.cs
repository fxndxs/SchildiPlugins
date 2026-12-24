namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>Persistence for release radar subscriptions and bundled feed events.</summary>
public interface IRadarStore
{
    /// <summary>Adds a subscription if not already present.</summary>
    Task<RadarSubscriptionRecord> UpsertSubscriptionAsync(RadarSubscriptionRecord sub, CancellationToken ct);

    /// <summary>Gets subscriptions for a user (or all users when null).</summary>
    Task<IReadOnlyList<RadarSubscriptionRecord>> GetSubscriptionsAsync(Guid? userId, CancellationToken ct);

    /// <summary>Deletes a subscription owned by the caller.</summary>
    Task<bool> DeleteSubscriptionAsync(Guid subscriptionId, Guid userId, CancellationToken ct);

    /// <summary>Upserts or bundles a newly arrived release event within a 30-minute bundling window.</summary>
    Task<RadarFeedEventRecord> UpsertBundledEventAsync(
        Guid userId,
        string bundleKey,
        Guid primaryItemId,
        Guid addedItemId,
        string headline,
        string reason,
        DateTimeOffset nowUtc,
        CancellationToken ct);

    /// <summary>Gets feed events for a user ordered newest first.</summary>
    Task<IReadOnlyList<RadarFeedEventRecord>> GetFeedAsync(Guid userId, CancellationToken ct);

    /// <summary>Marks all unread feed events for a user as read.</summary>
    Task<int> MarkAllFeedReadAsync(Guid userId, CancellationToken ct);

    /// <summary>Removes the events of all users that name one of the items.</summary>
    Task<int> RemoveItemsAsync(IReadOnlySet<Guid> itemIds, CancellationToken ct);

    /// <summary>Prunes old radar feed events.</summary>
    Task<int> PruneAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IRadarStore"/>.</summary>
public sealed class JsonRadarStore : IRadarStore, IDisposable
{
    private static readonly TimeSpan BundleWindow = TimeSpan.FromMinutes(30);
    private readonly AtomicJsonFile<RadarFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonRadarStore"/>.</summary>
    public JsonRadarStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<RadarFileState>(pathProvider, "radar.json");
    }

    /// <inheritdoc />
    public Task<RadarSubscriptionRecord> UpsertSubscriptionAsync(RadarSubscriptionRecord sub, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var existing = s.Subscriptions.FirstOrDefault(x =>
                x.UserId == sub.UserId
                && string.Equals(x.Kind, sub.Kind, StringComparison.OrdinalIgnoreCase)
                && ((sub.TargetId.HasValue && x.TargetId == sub.TargetId)
                    || (!sub.TargetId.HasValue && string.Equals(x.TargetName, sub.TargetName, StringComparison.OrdinalIgnoreCase))));

            if (existing is not null)
            {
                return (existing, false);
            }

            s.Subscriptions.Add(sub);
            return (sub, true);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<RadarSubscriptionRecord>> GetSubscriptionsAsync(Guid? userId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<RadarSubscriptionRecord>>(s =>
            s.Subscriptions
                .Where(x => !userId.HasValue || x.UserId == userId.Value)
                .OrderBy(x => x.TargetName, StringComparer.OrdinalIgnoreCase)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<bool> DeleteSubscriptionAsync(Guid subscriptionId, Guid userId, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Subscriptions.RemoveAll(x => x.Id == subscriptionId && x.UserId == userId);
            return (removed > 0, removed > 0);
        }, ct);

    /// <inheritdoc />
    public Task<RadarFeedEventRecord> UpsertBundledEventAsync(
        Guid userId,
        string bundleKey,
        Guid primaryItemId,
        Guid addedItemId,
        string headline,
        string reason,
        DateTimeOffset nowUtc,
        CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var existing = s.Events.FirstOrDefault(e =>
                e.UserId == userId
                && string.Equals(e.BundleKey, bundleKey, StringComparison.OrdinalIgnoreCase)
                && (nowUtc - e.UpdatedAtUtc) <= BundleWindow);

            if (existing is not null)
            {
                if (!existing.BundledItemIds.Contains(addedItemId))
                {
                    existing.BundledItemIds.Add(addedItemId);
                }

                existing.Headline = headline;
                existing.UpdatedAtUtc = nowUtc;
                existing.IsRead = false;
                return (existing, true);
            }

            var created = new RadarFeedEventRecord
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                BundleKey = bundleKey,
                ItemId = primaryItemId,
                Headline = headline,
                Reason = reason,
                BundledItemIds = [addedItemId],
                UpdatedAtUtc = nowUtc,
                IsRead = false
            };
            s.Events.Add(created);
            return (created, true);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<RadarFeedEventRecord>> GetFeedAsync(Guid userId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<RadarFeedEventRecord>>(s =>
            s.Events
                .Where(e => e.UserId == userId)
                .OrderByDescending(e => e.UpdatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<int> MarkAllFeedReadAsync(Guid userId, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var count = 0;
            foreach (var e in s.Events)
            {
                if (e.UserId == userId && !e.IsRead)
                {
                    e.IsRead = true;
                    count++;
                }
            }

            return (count, count > 0);
        }, ct);

    /// <inheritdoc />
    public Task<int> RemoveItemsAsync(IReadOnlySet<Guid> itemIds, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Events.RemoveAll(e => itemIds.Contains(e.ItemId) || e.BundledItemIds.Any(itemIds.Contains));
            return (removed, removed > 0);
        }, ct);

    /// <inheritdoc />
    public Task<int> PruneAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var cutoff = nowUtc - retention;
            var removed = s.Events.RemoveAll(e => e.UpdatedAtUtc < cutoff);
            return (removed, removed > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class RadarFileState
    {
        public List<RadarSubscriptionRecord> Subscriptions { get; set; } = [];
        public List<RadarFeedEventRecord> Events { get; set; } = [];
    }
}
