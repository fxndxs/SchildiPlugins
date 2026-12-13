using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiMessage.Storage;

/// <summary>
/// Persistence contract for short share links and QR code bridges.
/// </summary>
public interface IShareLinkStore
{
    /// <summary>
    /// Adds a new share link record atomically. Returns <see langword="false"/> if the code already exists.
    /// </summary>
    Task<bool> TryAddAsync(ShareLinkRecord record, CancellationToken cancellationToken);

    /// <summary>
    /// Gets a share link by its short code (case-sensitive).
    /// </summary>
    Task<ShareLinkRecord?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// Returns all active (non-expired) share links created by <paramref name="creatorUserId"/>, newest first.
    /// </summary>
    Task<IReadOnlyList<ShareLinkRecord>> GetActiveByCreatorAsync(
        Guid creatorUserId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a share link by code.
    /// </summary>
    Task<bool> DeleteAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// Removes all share links expired at or before <paramref name="utcNow"/>.
    /// </summary>
    Task<int> PruneExpiredAsync(DateTimeOffset utcNow, CancellationToken cancellationToken);
}

/// <summary>
/// Thread-safe, atomically persisted JSON store for short share links.
/// </summary>
public sealed class JsonShareLinkStore : IShareLinkStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IPluginDataPathProvider _pathProvider;
    private readonly ILogger<JsonShareLinkStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private Dictionary<string, ShareLinkRecord>? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonShareLinkStore"/> class.
    /// </summary>
    public JsonShareLinkStore(IPluginDataPathProvider pathProvider, ILogger<JsonShareLinkStore> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
    }

    private string FilePath => Path.Combine(_pathProvider.DataDirectoryPath, "shares.json");

    /// <inheritdoc />
    public async Task<bool> TryAddAsync(ShareLinkRecord record, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            if (dict.ContainsKey(record.Code))
            {
                return false;
            }

            dict[record.Code] = record.Clone();
            await PersistAsync(dict, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<ShareLinkRecord?> GetByCodeAsync(string code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return dict.TryGetValue(code, out var found) ? found.Clone() : null;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShareLinkRecord>> GetActiveByCreatorAsync(
        Guid creatorUserId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return dict.Values
                .Where(s => s.CreatorUserId == creatorUserId && !s.IsExpiredAt(utcNow))
                .OrderByDescending(s => s.CreatedAtUtc)
                .Select(s => s.Clone())
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(string code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            if (!dict.Remove(code))
            {
                return false;
            }

            await PersistAsync(dict, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<int> PruneExpiredAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var expiredCodes = dict.Values
                .Where(s => s.IsExpiredAt(utcNow))
                .Select(s => s.Code)
                .ToList();

            if (expiredCodes.Count == 0)
            {
                return 0;
            }

            foreach (var code in expiredCodes)
            {
                dict.Remove(code);
            }

            await PersistAsync(dict, cancellationToken).ConfigureAwait(false);
            return expiredCodes.Count;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();

    private async Task<Dictionary<string, ShareLinkRecord>> EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        var path = FilePath;
        if (!File.Exists(path))
        {
            _cache = new Dictionary<string, ShareLinkRecord>(StringComparer.Ordinal);
            return _cache;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var loaded = await JsonSerializer
                .DeserializeAsync<List<ShareLinkRecord>>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);

            _cache = new Dictionary<string, ShareLinkRecord>(StringComparer.Ordinal);
            if (loaded is not null)
            {
                foreach (var record in loaded)
                {
                    if (!string.IsNullOrWhiteSpace(record.Code))
                    {
                        _cache[record.Code] = record;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read share links store at {FilePath}; starting empty.", path);
            _cache = new Dictionary<string, ShareLinkRecord>(StringComparer.Ordinal);
        }

        return _cache;
    }

    private async Task PersistAsync(Dictionary<string, ShareLinkRecord> dict, CancellationToken cancellationToken)
    {
        var directory = _pathProvider.DataDirectoryPath;
        Directory.CreateDirectory(directory);

        var targetPath = FilePath;
        var tempPath = Path.Combine(directory, $"shares.{Guid.NewGuid():N}.tmp");

        try
        {
            var list = dict.Values.OrderByDescending(s => s.CreatedAtUtc).ToList();
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, list, JsonOptions, cancellationToken).ConfigureAwait(false);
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
                    // Best-effort cleanup.
                }
            }

            throw;
        }
    }
}
