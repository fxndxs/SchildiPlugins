namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>
/// Links an unlock code to a library item. Whether the item is hidden is decided by the tag on the item itself;
/// losing this file therefore never reveals anything, it only invalidates printed codes.
/// </summary>
public sealed class ReleaseRecord
{
    /// <summary>Gets or sets the secret code printed as QR.</summary>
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

    /// <summary>Marks a code as used; returns null for an unknown code.</summary>
    public Task<ReleaseRecord?> UnlockAsync(string code, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var record = s.Releases.FirstOrDefault(r => string.Equals(r.Code, code, StringComparison.Ordinal));
            if (record is null or { UnlockedAtUtc: not null })
            {
                return (record, false);
            }

            record.UnlockedAtUtc = nowUtc;
            return (record, true);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class ReleaseFileState
    {
        public List<ReleaseRecord> Releases { get; set; } = [];
    }
}
