namespace Jellyfin.Plugin.SchildiSocial.Storage;

/// <summary>Persistence for scene moments, chapter name overlays, and book-club quotes.</summary>
public interface IMomentStore
{
    /// <summary>Gets moments for an item visible to the caller (own + shared).</summary>
    Task<IReadOnlyList<SceneMomentRecord>> GetMomentsForItemAsync(Guid itemId, Guid viewerUserId, CancellationToken ct);

    /// <summary>Gets counts of visible moments grouped by item IDs.</summary>
    Task<IReadOnlyDictionary<Guid, int>> GetMomentCountsAsync(IReadOnlyCollection<Guid> itemIds, Guid viewerUserId, CancellationToken ct);

    /// <summary>Gets all HomeTheaterDemo moments visible to the caller.</summary>
    Task<IReadOnlyList<SceneMomentRecord>> GetDemoReelAsync(Guid viewerUserId, CancellationToken ct);

    /// <summary>Adds a new moment.</summary>
    Task AddMomentAsync(SceneMomentRecord record, CancellationToken ct);

    /// <summary>Updates a moment owned by the caller.</summary>
    Task<SceneMomentRecord?> UpdateMomentAsync(Guid momentId, Guid callerUserId, Action<SceneMomentRecord> apply, CancellationToken ct);

    /// <summary>Deletes a moment if owned by caller or caller is admin.</summary>
    Task<bool> DeleteMomentAsync(Guid momentId, Guid callerUserId, bool isAdmin, CancellationToken ct);

    /// <summary>Gets custom chapter labels for an item.</summary>
    Task<IReadOnlyDictionary<int, string>> GetChapterLabelsAsync(Guid itemId, CancellationToken ct);

    /// <summary>Replaces custom chapter labels for an item.</summary>
    Task SetChapterLabelsAsync(Guid itemId, Dictionary<int, string> labels, CancellationToken ct);

    /// <summary>Gets shared book-club quotes for a book item.</summary>
    Task<IReadOnlyList<BookQuoteRecord>> GetBookQuotesAsync(Guid itemId, CancellationToken ct);

    /// <summary>Adds a book-club quote.</summary>
    Task AddBookQuoteAsync(BookQuoteRecord quote, CancellationToken ct);

    /// <summary>Deletes a book-club quote if authorized.</summary>
    Task<bool> DeleteBookQuoteAsync(Guid quoteId, Guid callerUserId, bool isAdmin, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IMomentStore"/>.</summary>
public sealed class JsonMomentStore : IMomentStore, IDisposable
{
    private readonly AtomicJsonFile<MomentsFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonMomentStore"/>.</summary>
    public JsonMomentStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<MomentsFileState>(pathProvider, "moments.json");
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SceneMomentRecord>> GetMomentsForItemAsync(Guid itemId, Guid viewerUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<SceneMomentRecord>>(s =>
            s.Moments
                .Where(m => m.ItemId == itemId && (m.IsShared || m.UserId == viewerUserId))
                .OrderBy(m => m.StartPositionTicks)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, int>> GetMomentCountsAsync(IReadOnlyCollection<Guid> itemIds, Guid viewerUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyDictionary<Guid, int>>(s =>
        {
            var set = itemIds.ToHashSet();
            return s.Moments
                .Where(m => set.Contains(m.ItemId) && (m.IsShared || m.UserId == viewerUserId))
                .GroupBy(m => m.ItemId)
                .ToDictionary(g => g.Key, g => g.Count());
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<SceneMomentRecord>> GetDemoReelAsync(Guid viewerUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<SceneMomentRecord>>(s =>
            s.Moments
                .Where(m => string.Equals(m.Category, "HomeTheaterDemo", StringComparison.OrdinalIgnoreCase)
                    && (m.IsShared || m.UserId == viewerUserId))
                .OrderByDescending(m => m.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task AddMomentAsync(SceneMomentRecord record, CancellationToken ct) =>
        _file.UpdateAsync(s => { s.Moments.Add(record); return (true, true); }, ct);

    /// <inheritdoc />
    public Task<SceneMomentRecord?> UpdateMomentAsync(Guid momentId, Guid callerUserId, Action<SceneMomentRecord> apply, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var m = s.Moments.FirstOrDefault(x => x.Id == momentId && x.UserId == callerUserId);
            if (m is null) return ((SceneMomentRecord?)null, false);
            apply(m);
            return (m, true);
        }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteMomentAsync(Guid momentId, Guid callerUserId, bool isAdmin, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var m = s.Moments.FirstOrDefault(x => x.Id == momentId && (isAdmin || x.UserId == callerUserId));
            if (m is null) return (false, false);
            s.Moments.Remove(m);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<int, string>> GetChapterLabelsAsync(Guid itemId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyDictionary<int, string>>(s =>
        {
            var entry = s.ChapterLabels.FirstOrDefault(c => c.ItemId == itemId);
            return entry is null ? new Dictionary<int, string>() : new Dictionary<int, string>(entry.Labels);
        }, ct);

    /// <inheritdoc />
    public Task SetChapterLabelsAsync(Guid itemId, Dictionary<int, string> labels, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.ChapterLabels.RemoveAll(c => c.ItemId == itemId);
            if (labels.Count > 0)
            {
                s.ChapterLabels.Add(new ItemChapterLabelsRecord { ItemId = itemId, Labels = labels });
            }

            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<BookQuoteRecord>> GetBookQuotesAsync(Guid itemId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<BookQuoteRecord>>(s =>
            s.BookQuotes.Where(q => q.ItemId == itemId).OrderByDescending(q => q.CreatedAtUtc).ToList(), ct);

    /// <inheritdoc />
    public Task AddBookQuoteAsync(BookQuoteRecord quote, CancellationToken ct) =>
        _file.UpdateAsync(s => { s.BookQuotes.Add(quote); return (true, true); }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteBookQuoteAsync(Guid quoteId, Guid callerUserId, bool isAdmin, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var q = s.BookQuotes.FirstOrDefault(x => x.Id == quoteId && (isAdmin || x.UserId == callerUserId));
            if (q is null) return (false, false);
            s.BookQuotes.Remove(q);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class MomentsFileState
    {
        public List<SceneMomentRecord> Moments { get; set; } = [];
        public List<ItemChapterLabelsRecord> ChapterLabels { get; set; } = [];
        public List<BookQuoteRecord> BookQuotes { get; set; } = [];
    }
}
