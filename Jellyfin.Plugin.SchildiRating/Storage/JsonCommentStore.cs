using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiRating.Storage;

/// <summary>
/// Thread-safe, atomically persisted JSON store for item comments.
/// </summary>
public sealed class JsonCommentStore : ICommentStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IPluginDataPathProvider _pathProvider;
    private readonly ILogger<JsonCommentStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private List<CommentRecord>? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonCommentStore"/> class.
    /// </summary>
    /// <param name="pathProvider">Plugin data directory provider.</param>
    /// <param name="logger">Logger instance.</param>
    public JsonCommentStore(IPluginDataPathProvider pathProvider, ILogger<JsonCommentStore> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
    }

    private string FilePath => Path.Combine(_pathProvider.DataDirectoryPath, "comments.json");

    /// <inheritdoc />
    public async Task<IReadOnlyList<CommentRecord>> GetByItemIdAsync(
        Guid itemId,
        bool newestFirst,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var filtered = items.Where(c => c.ItemId == itemId);
            var ordered = newestFirst
                ? filtered.OrderByDescending(c => c.CreatedAtUtc)
                : filtered.OrderBy(c => c.CreatedAtUtc);

            return ordered.Select(c => c.Clone()).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<CommentRecord>>> GetByItemIdsAsync(
        IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<CommentRecord>>();
        }

        var idSet = itemIds as HashSet<Guid> ?? new HashSet<Guid>(itemIds);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var grouped = items
                .Where(c => idSet.Contains(c.ItemId))
                .GroupBy(c => c.ItemId)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<CommentRecord>)g
                        .OrderByDescending(c => c.CreatedAtUtc)
                        .Select(c => c.Clone())
                        .ToList());

            return grouped;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, int>> GetCountsByItemIdsAsync(
        IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var idSet = itemIds as HashSet<Guid> ?? new HashSet<Guid>(itemIds);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return items
                .Where(c => idSet.Contains(c.ItemId))
                .GroupBy(c => c.ItemId)
                .ToDictionary(g => g.Key, g => g.Count());
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<CommentRecord?> GetByIdAsync(Guid commentId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return items.FirstOrDefault(c => c.Id == commentId)?.Clone();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CommentRecord>> GetRecentAsync(int maxResults, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return items
                .OrderByDescending(c => c.CreatedAtUtc)
                .Take(Math.Max(0, maxResults))
                .Select(c => c.Clone())
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<CommentRecord> AddAsync(CommentRecord record, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var copy = record.Clone();
            items.Add(copy);
            await PersistAsync(items, cancellationToken).ConfigureAwait(false);
            return copy.Clone();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<CommentRecord?> UpdateAsync(
        Guid commentId,
        string text,
        bool isSpoiler,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var existing = items.FirstOrDefault(c => c.Id == commentId);
            if (existing is null)
            {
                return null;
            }

            existing.Text = text;
            existing.IsSpoiler = isSpoiler;
            existing.UpdatedAtUtc = updatedAtUtc;
            await PersistAsync(items, cancellationToken).ConfigureAwait(false);
            return existing.Clone();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid commentId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var removed = items.RemoveAll(c => c.Id == commentId) > 0;
            if (removed)
            {
                await PersistAsync(items, cancellationToken).ConfigureAwait(false);
            }

            return removed;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _lock.Dispose();
    }

    private async Task<List<CommentRecord>> EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        var path = FilePath;
        if (!File.Exists(path))
        {
            _cache = [];
            return _cache;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var loaded = await JsonSerializer
                .DeserializeAsync<List<CommentRecord>>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            _cache = loaded ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read comments store at {FilePath}; starting with an empty list.", path);
            _cache = [];
        }

        return _cache;
    }

    private async Task PersistAsync(List<CommentRecord> items, CancellationToken cancellationToken)
    {
        var directory = _pathProvider.DataDirectoryPath;
        Directory.CreateDirectory(directory);

        var targetPath = FilePath;
        var tempPath = Path.Combine(directory, $"comments.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, items, JsonOptions, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // Best-effort cleanup of temp file.
                }
            }

            throw;
        }
    }
}
