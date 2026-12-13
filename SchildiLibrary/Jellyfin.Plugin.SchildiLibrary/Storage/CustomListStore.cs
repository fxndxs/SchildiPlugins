namespace Jellyfin.Plugin.SchildiLibrary.Storage;

/// <summary>Persistence for timelines, custom/collaborative lists, and smart lists.</summary>
public interface ICustomListStore
{
    /// <summary>Gets all lists visible to <paramref name="userId"/> (own + shared/collaborative).</summary>
    Task<IReadOnlyList<CustomListRecord>> GetVisibleAsync(Guid userId, CancellationToken ct);

    /// <summary>Gets a single list by ID.</summary>
    Task<CustomListRecord?> GetByIdAsync(Guid listId, CancellationToken ct);

    /// <summary>Counts how many lists a user owns.</summary>
    Task<int> CountOwnedAsync(Guid userId, CancellationToken ct);

    /// <summary>Adds a new list.</summary>
    Task AddAsync(CustomListRecord list, CancellationToken ct);

    /// <summary>Mutates a list atomically.</summary>
    Task<CustomListRecord?> MutateAsync(Guid listId, Func<CustomListRecord, bool> mutator, CancellationToken ct);

    /// <summary>Deletes a list.</summary>
    Task<bool> DeleteAsync(Guid listId, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="ICustomListStore"/>.</summary>
public sealed class JsonCustomListStore : ICustomListStore, IDisposable
{
    private readonly AtomicJsonFile<ListsFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonCustomListStore"/>.</summary>
    public JsonCustomListStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<ListsFileState>(pathProvider, "lists.json");
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<CustomListRecord>> GetVisibleAsync(Guid userId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<CustomListRecord>>(s =>
            s.Lists
                .Where(l => l.OwnerUserId == userId || l.Visibility is "SharedReadOnly" or "Collaborative")
                .OrderByDescending(l => l.UpdatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<CustomListRecord?> GetByIdAsync(Guid listId, CancellationToken ct) =>
        _file.ReadAsync(s => s.Lists.FirstOrDefault(l => l.Id == listId), ct);

    /// <inheritdoc />
    public Task<int> CountOwnedAsync(Guid userId, CancellationToken ct) =>
        _file.ReadAsync(s => s.Lists.Count(l => l.OwnerUserId == userId), ct);

    /// <inheritdoc />
    public Task AddAsync(CustomListRecord list, CancellationToken ct) =>
        _file.UpdateAsync(s => { s.Lists.Add(list); return (true, true); }, ct);

    /// <inheritdoc />
    public Task<CustomListRecord?> MutateAsync(Guid listId, Func<CustomListRecord, bool> mutator, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var list = s.Lists.FirstOrDefault(l => l.Id == listId);
            if (list is null) return ((CustomListRecord?)null, false);
            var dirty = mutator(list);
            return (list, dirty);
        }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteAsync(Guid listId, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Lists.RemoveAll(l => l.Id == listId);
            return (removed > 0, removed > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class ListsFileState
    {
        public List<CustomListRecord> Lists { get; set; } = [];
    }
}
