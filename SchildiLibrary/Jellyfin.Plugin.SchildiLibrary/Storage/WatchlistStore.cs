namespace Jellyfin.Plugin.SchildiLibrary.Storage;

/// <summary>Persistence for dedicated per-user watchlists.</summary>
public interface IWatchlistStore
{
    /// <summary>Gets watchlist records for a user ordered newest first.</summary>
    Task<IReadOnlyList<WatchlistRecord>> GetByUserAsync(Guid userId, CancellationToken ct);

    /// <summary>Adds an item to a user's watchlist (idempotent).</summary>
    Task<WatchlistRecord> AddAsync(Guid userId, Guid itemId, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Removes an item from a user's watchlist.</summary>
    Task<bool> RemoveAsync(Guid userId, Guid itemId, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IWatchlistStore"/>.</summary>
public sealed class JsonWatchlistStore : IWatchlistStore, IDisposable
{
    private readonly AtomicJsonFile<WatchlistFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonWatchlistStore"/>.</summary>
    public JsonWatchlistStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<WatchlistFileState>(pathProvider, "watchlist.json");
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<WatchlistRecord>> GetByUserAsync(Guid userId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<WatchlistRecord>>(s =>
            s.Items.Where(x => x.UserId == userId).OrderByDescending(x => x.AddedAtUtc).ToList(), ct);

    /// <inheritdoc />
    public Task<WatchlistRecord> AddAsync(Guid userId, Guid itemId, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var existing = s.Items.FirstOrDefault(x => x.UserId == userId && x.ItemId == itemId);
            if (existing is not null) return (existing, false);
            var rec = new WatchlistRecord { UserId = userId, ItemId = itemId, AddedAtUtc = nowUtc };
            s.Items.Add(rec);
            return (rec, true);
        }, ct);

    /// <inheritdoc />
    public Task<bool> RemoveAsync(Guid userId, Guid itemId, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Items.RemoveAll(x => x.UserId == userId && x.ItemId == itemId);
            return (removed > 0, removed > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class WatchlistFileState
    {
        public List<WatchlistRecord> Items { get; set; } = [];
    }
}
