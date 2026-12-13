using Jellyfin.Plugin.SchildiLibrary.Models;

namespace Jellyfin.Plugin.SchildiLibrary.Storage;

/// <summary>Persistence for SchildiBooks highlights (CRDT tombstone merge) and per-user profile sync namespaces.</summary>
public interface ISyncStore
{
    /// <summary>Gets all highlights (including tombstones) for a user's book.</summary>
    Task<IReadOnlyList<BookHighlightDto>> GetHighlightsAsync(Guid userId, Guid itemId, CancellationToken ct);

    /// <summary>Merges incoming highlights using per-highlight UpdatedAtUtc last-writer-wins with tombstones.</summary>
    Task<IReadOnlyList<BookHighlightDto>> MergeHighlightsAsync(Guid userId, Guid itemId, IReadOnlyList<BookHighlightDto> incoming, CancellationToken ct);

    /// <summary>Gets a saved profile sync namespace record.</summary>
    Task<ProfileNamespaceRecord?> GetNamespaceAsync(Guid userId, string ns, CancellationToken ct);

    /// <summary>Upserts a profile sync namespace record.</summary>
    Task<ProfileNamespaceRecord> SaveNamespaceAsync(Guid userId, string ns, string rawJson, DateTimeOffset nowUtc, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="ISyncStore"/>.</summary>
public sealed class JsonSyncStore : ISyncStore, IDisposable
{
    private readonly AtomicJsonFile<SyncFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonSyncStore"/>.</summary>
    public JsonSyncStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<SyncFileState>(pathProvider, "sync.json");
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<BookHighlightDto>> GetHighlightsAsync(Guid userId, Guid itemId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<BookHighlightDto>>(s =>
        {
            var bucket = s.BookHighlights.FirstOrDefault(b => b.UserId == userId && b.ItemId == itemId);
            return bucket is null ? [] : bucket.Highlights.ToList();
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<BookHighlightDto>> MergeHighlightsAsync(
        Guid userId, Guid itemId, IReadOnlyList<BookHighlightDto> incoming, CancellationToken ct) =>
        _file.UpdateAsync<IReadOnlyList<BookHighlightDto>>(s =>
        {
            var bucket = s.BookHighlights.FirstOrDefault(b => b.UserId == userId && b.ItemId == itemId);
            if (bucket is null)
            {
                bucket = new BookHighlightsBucket { UserId = userId, ItemId = itemId };
                s.BookHighlights.Add(bucket);
            }

            var byId = bucket.Highlights.ToDictionary(h => h.Id);
            var changed = false;

            foreach (var h in incoming)
            {
                if (h.Id == Guid.Empty) continue;
                if (!byId.TryGetValue(h.Id, out var existing) || h.UpdatedAtUtc > existing.UpdatedAtUtc
                    || (h.UpdatedAtUtc == existing.UpdatedAtUtc && h.Deleted && !existing.Deleted))
                {
                    byId[h.Id] = h;
                    changed = true;
                }
            }

            if (changed)
            {
                bucket.Highlights = byId.Values.OrderBy(x => x.Locator, StringComparer.Ordinal).ToList();
            }

            return (bucket.Highlights.ToList(), changed);
        }, ct);

    /// <inheritdoc />
    public Task<ProfileNamespaceRecord?> GetNamespaceAsync(Guid userId, string ns, CancellationToken ct) =>
        _file.ReadAsync(s => s.Namespaces.FirstOrDefault(n =>
            n.UserId == userId && string.Equals(n.Namespace, ns, StringComparison.OrdinalIgnoreCase)), ct);

    /// <inheritdoc />
    public Task<ProfileNamespaceRecord> SaveNamespaceAsync(Guid userId, string ns, string rawJson, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Namespaces.RemoveAll(n => n.UserId == userId && string.Equals(n.Namespace, ns, StringComparison.OrdinalIgnoreCase));
            var rec = new ProfileNamespaceRecord
            {
                UserId = userId,
                Namespace = ns,
                RawJson = rawJson,
                UpdatedAtUtc = nowUtc
            };
            s.Namespaces.Add(rec);
            return (rec, true);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class SyncFileState
    {
        public List<BookHighlightsBucket> BookHighlights { get; set; } = [];
        public List<ProfileNamespaceRecord> Namespaces { get; set; } = [];
    }
}
