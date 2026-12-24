namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>
/// Links an unlock code to a library item. Whether the item is hidden is decided by the tag on the item itself;
/// losing this file therefore never reveals anything, it only invalidates printed codes.
/// </summary>
public sealed class ReleaseRecord
{
    /// <summary>Gets or sets the secret code printed as QR. Titles locked together share it.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the locked item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets what identifies the title across a replaced file (new file = new item ID).</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets when the title was locked.</summary>
    public DateTimeOffset LockedAtUtc { get; set; }

    /// <summary>Gets or sets when the title was unlocked; null while locked.</summary>
    public DateTimeOffset? UnlockedAtUtc { get; set; }
}

/// <summary>JSON-backed store for unlock codes (<c>releases.json</c>).</summary>
public sealed class ReleaseStore : IDisposable
{
    private readonly AtomicJsonFile<ReleaseFileState> _file;

    /// <summary>Initializes a new instance of <see cref="ReleaseStore"/>.</summary>
    public ReleaseStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<ReleaseFileState>(pathProvider, "releases.json");
    }

    /// <summary>Finds the record matching the predicate, or null.</summary>
    public Task<ReleaseRecord?> FindAsync(Func<ReleaseRecord, bool> predicate, CancellationToken ct) =>
        _file.ReadAsync(s => s.Releases.FirstOrDefault(predicate), ct);

    /// <summary>Returns all records of a code, unlocked ones included.</summary>
    public Task<IReadOnlyList<ReleaseRecord>> GetByCodeAsync(string code, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<ReleaseRecord>>(s => s.Releases.Where(r => string.Equals(r.Code, code, StringComparison.Ordinal)).ToList(), ct);

    /// <summary>
    /// Returns the item's locked record, creating it if needed. A record that was already unlocked is replaced:
    /// its code is known to whoever scanned it and must not work a second time.
    /// </summary>
    public Task<ReleaseRecord> LockAsync(Guid itemId, string key, string newCode, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var existing = s.Releases.FirstOrDefault(r => r.ItemId == itemId || r.Key == key);
            if (existing is { UnlockedAtUtc: null })
            {
                if (existing.ItemId == itemId && existing.Key == key)
                {
                    return (existing, false);
                }

                existing.ItemId = itemId;
                existing.Key = key;
                return (existing, true);
            }

            s.Releases.RemoveAll(r => r.ItemId == itemId || r.Key == key);
            var created = new ReleaseRecord { Code = newCode, ItemId = itemId, Key = key, LockedAtUtc = nowUtc };
            s.Releases.Add(created);
            return (created, true);
        }, ct);

    /// <summary>
    /// Gives the locked items one common code and returns it. Their previous codes stop working;
    /// the same selection keeps the code it already shares.
    /// </summary>
    public Task<string> ShareCodeAsync(IReadOnlySet<Guid> itemIds, string newCode, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var records = s.Releases.Where(r => r.UnlockedAtUtc is null && itemIds.Contains(r.ItemId)).ToList();
            var code = records[0].Code;
            if (records.All(r => r.Code == code) && s.Releases.Count(r => r.Code == code) == records.Count)
            {
                return (code, false);
            }

            records.ForEach(r => r.Code = newCode);
            return (newCode, true);
        }, ct);

    /// <summary>Marks a code as used and returns all its records; empty for an unknown code.</summary>
    public Task<IReadOnlyList<ReleaseRecord>> UnlockAsync(string code, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync<IReadOnlyList<ReleaseRecord>>(s =>
        {
            var records = s.Releases.Where(r => string.Equals(r.Code, code, StringComparison.Ordinal)).ToList();
            var locked = records.Where(r => r.UnlockedAtUtc is null).ToList();
            locked.ForEach(r => r.UnlockedAtUtc = nowUtc);
            return (records, locked.Count > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class ReleaseFileState
    {
        public List<ReleaseRecord> Releases { get; set; } = [];
    }
}
