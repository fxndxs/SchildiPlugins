using System.Text.Json;

namespace Jellyfin.Plugin.SchildiSocial.Storage;

/// <summary>Persistence for item comments.</summary>
public interface ICommentStore
{
    /// <summary>Gets comments for a single item.</summary>
    Task<IReadOnlyList<CommentRecord>> GetByItemIdAsync(Guid itemId, bool newestFirst, CancellationToken ct);

    /// <summary>Gets comments grouped by item IDs.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<CommentRecord>>> GetByItemIdsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>Gets most recent comments across all items.</summary>
    Task<IReadOnlyList<CommentRecord>> GetRecentAsync(int limit, CancellationToken ct);

    /// <summary>Adds a new comment.</summary>
    Task AddAsync(CommentRecord record, CancellationToken ct);

    /// <summary>Updates an existing comment if authorized.</summary>
    Task<CommentRecord?> UpdateAsync(Guid commentId, Guid callerUserId, string text, bool isSpoiler, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Deletes a comment if authorized.</summary>
    Task<bool> DeleteAsync(Guid commentId, Guid callerUserId, bool isAdmin, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="ICommentStore"/>.</summary>
public sealed class JsonCommentStore : ICommentStore, IDisposable
{
    private readonly AtomicJsonFile<CommentsFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonCommentStore"/>.</summary>
    public JsonCommentStore(IPluginDataPathProvider pathProvider)
    {
        var dataDir = pathProvider.DataDirectoryPath;
        _file = new AtomicJsonFile<CommentsFileState>(pathProvider, "comments.json", s => ImportLegacyComments(s, dataDir));
    }

    /// <summary>
    /// SchildiSocial 2.0 replaced SchildiRating under the same plugin GUID, but Jellyfin keys a plugin's
    /// data folder by assembly name: the old comments stayed in <c>plugins/Jellyfin.Plugin.SchildiRating</c>
    /// and nobody saw them anymore. Merge them in once (by comment ID); the old file stays untouched.
    /// </summary>
    private static bool ImportLegacyComments(CommentsFileState state, string dataDir)
    {
        if (state.LegacyImported) return false;
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(dataDir));
        var legacyFile = parent is null ? null : Path.Combine(parent, "Jellyfin.Plugin.SchildiRating", "comments.json");
        if (legacyFile is not null && File.Exists(legacyFile))
        {
            try
            {
                var legacy = JsonSerializer.Deserialize<List<CommentRecord>>(
                    File.ReadAllText(legacyFile), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
                var known = state.Comments.Select(c => c.Id).ToHashSet();
                state.Comments.AddRange(legacy.Where(c => c.Id != Guid.Empty && known.Add(c.Id)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return false; // ponytail: next server start tries again
            }
        }

        state.LegacyImported = true;
        return true;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<CommentRecord>> GetByItemIdAsync(Guid itemId, bool newestFirst, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<CommentRecord>>(s =>
        {
            var q = s.Comments.Where(c => c.ItemId == itemId);
            return (newestFirst ? q.OrderByDescending(c => c.CreatedAtUtc) : q.OrderBy(c => c.CreatedAtUtc)).ToList();
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<CommentRecord>>> GetByItemIdsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyDictionary<Guid, IReadOnlyList<CommentRecord>>>(s =>
        {
            var set = itemIds.ToHashSet();
            return s.Comments
                .Where(c => set.Contains(c.ItemId))
                .GroupBy(c => c.ItemId)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<CommentRecord>)g.OrderByDescending(c => c.CreatedAtUtc).ToList());
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<CommentRecord>> GetRecentAsync(int limit, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<CommentRecord>>(s =>
            s.Comments.OrderByDescending(c => c.CreatedAtUtc).Take(limit).ToList(), ct);

    /// <inheritdoc />
    public Task AddAsync(CommentRecord record, CancellationToken ct) =>
        _file.UpdateAsync(s => { s.Comments.Add(record); return (true, true); }, ct);

    /// <inheritdoc />
    public Task<CommentRecord?> UpdateAsync(Guid commentId, Guid callerUserId, string text, bool isSpoiler, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var c = s.Comments.FirstOrDefault(x => x.Id == commentId && x.UserId == callerUserId);
            if (c is null) return ((CommentRecord?)null, false);
            c.Text = text;
            c.IsSpoiler = isSpoiler;
            c.UpdatedAtUtc = nowUtc;
            return (c, true);
        }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteAsync(Guid commentId, Guid callerUserId, bool isAdmin, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var c = s.Comments.FirstOrDefault(x => x.Id == commentId && (isAdmin || x.UserId == callerUserId));
            if (c is null) return (false, false);
            s.Comments.Remove(c);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class CommentsFileState
    {
        public List<CommentRecord> Comments { get; set; } = [];

        /// <summary>Gets or sets whether the former SchildiRating comments were merged in.</summary>
        public bool LegacyImported { get; set; }
    }
}
