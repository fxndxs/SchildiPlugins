using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiMessage.Storage;

/// <summary>
/// Persistence contract for direct media recommendations.
/// </summary>
public interface IMessageStore
{
    /// <summary>
    /// Adds one or more direct message records atomically.
    /// </summary>
    Task<IReadOnlyList<DirectMessageRecord>> AddRangeAsync(
        IReadOnlyList<DirectMessageRecord> records,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets a single message record by ID.
    /// </summary>
    Task<DirectMessageRecord?> GetByIdAsync(Guid messageId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns all visible inbox messages for <paramref name="recipientUserId"/>, newest first.
    /// </summary>
    Task<IReadOnlyList<DirectMessageRecord>> GetInboxAsync(Guid recipientUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns all sent messages authored by <paramref name="senderUserId"/>, newest first.
    /// </summary>
    Task<IReadOnlyList<DirectMessageRecord>> GetSentAsync(Guid senderUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks a single inbox message as read for <paramref name="recipientUserId"/>.
    /// </summary>
    Task<DirectMessageRecord?> MarkReadAsync(
        Guid messageId,
        Guid recipientUserId,
        DateTimeOffset readAtUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Marks all unread inbox messages for <paramref name="recipientUserId"/> as read.
    /// </summary>
    Task<int> MarkAllReadAsync(
        Guid recipientUserId,
        DateTimeOffset readAtUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Hides a message from the recipient's inbox without recalling it from the sender's sent list.
    /// </summary>
    Task<bool> HideForRecipientAsync(Guid messageId, Guid recipientUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Permanently removes a message (sender recall or administrator moderation).
    /// </summary>
    Task<bool> DeleteAsync(Guid messageId, CancellationToken cancellationToken);

    /// <summary>
    /// Prunes messages created before <paramref name="cutoffUtc"/>.
    /// </summary>
    Task<int> PruneOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken);
}

/// <summary>
/// Thread-safe, atomically persisted JSON store for direct media recommendations.
/// </summary>
public sealed class JsonMessageStore : IMessageStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IPluginDataPathProvider _pathProvider;
    private readonly ILogger<JsonMessageStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private List<DirectMessageRecord>? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonMessageStore"/> class.
    /// </summary>
    public JsonMessageStore(IPluginDataPathProvider pathProvider, ILogger<JsonMessageStore> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
    }

    private string FilePath => Path.Combine(_pathProvider.DataDirectoryPath, "messages.json");

    /// <inheritdoc />
    public async Task<IReadOnlyList<DirectMessageRecord>> AddRangeAsync(
        IReadOnlyList<DirectMessageRecord> records,
        CancellationToken cancellationToken)
    {
        if (records.Count == 0)
        {
            return [];
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var copies = records.Select(r => r.Clone()).ToList();
            items.AddRange(copies);
            await PersistAsync(items, cancellationToken).ConfigureAwait(false);
            return copies.Select(r => r.Clone()).ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<DirectMessageRecord?> GetByIdAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return items.FirstOrDefault(m => m.Id == messageId)?.Clone();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DirectMessageRecord>> GetInboxAsync(Guid recipientUserId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return items
                .Where(m => m.RecipientUserId == recipientUserId && !m.HiddenByRecipient)
                .OrderByDescending(m => m.CreatedAtUtc)
                .Select(m => m.Clone())
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DirectMessageRecord>> GetSentAsync(Guid senderUserId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return items
                .Where(m => m.SenderUserId == senderUserId)
                .OrderByDescending(m => m.CreatedAtUtc)
                .Select(m => m.Clone())
                .ToList();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<DirectMessageRecord?> MarkReadAsync(
        Guid messageId,
        Guid recipientUserId,
        DateTimeOffset readAtUtc,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var existing = items.FirstOrDefault(m =>
                m.Id == messageId && m.RecipientUserId == recipientUserId && !m.HiddenByRecipient);
            if (existing is null)
            {
                return null;
            }

            if (!existing.ReadAtUtc.HasValue)
            {
                existing.ReadAtUtc = readAtUtc;
                await PersistAsync(items, cancellationToken).ConfigureAwait(false);
            }

            return existing.Clone();
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<int> MarkAllReadAsync(
        Guid recipientUserId,
        DateTimeOffset readAtUtc,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var updated = 0;
            foreach (var message in items)
            {
                if (message.RecipientUserId == recipientUserId && !message.HiddenByRecipient && !message.ReadAtUtc.HasValue)
                {
                    message.ReadAtUtc = readAtUtc;
                    updated++;
                }
            }

            if (updated > 0)
            {
                await PersistAsync(items, cancellationToken).ConfigureAwait(false);
            }

            return updated;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> HideForRecipientAsync(Guid messageId, Guid recipientUserId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var existing = items.FirstOrDefault(m => m.Id == messageId && m.RecipientUserId == recipientUserId);
            if (existing is null || existing.HiddenByRecipient)
            {
                return false;
            }

            existing.HiddenByRecipient = true;
            await PersistAsync(items, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var removed = items.RemoveAll(m => m.Id == messageId) > 0;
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
    public async Task<int> PruneOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var items = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var removed = items.RemoveAll(m => m.CreatedAtUtc < cutoffUtc);
            if (removed > 0)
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
    public void Dispose() => _lock.Dispose();

    private async Task<List<DirectMessageRecord>> EnsureLoadedAsync(CancellationToken cancellationToken)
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
                .DeserializeAsync<List<DirectMessageRecord>>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            _cache = loaded ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read SchildiMessage store at {FilePath}; starting with an empty list.", path);
            _cache = [];
        }

        return _cache;
    }

    private async Task PersistAsync(List<DirectMessageRecord> items, CancellationToken cancellationToken)
    {
        var directory = _pathProvider.DataDirectoryPath;
        Directory.CreateDirectory(directory);

        var targetPath = FilePath;
        var tempPath = Path.Combine(directory, $"messages.{Guid.NewGuid():N}.tmp");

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
                    // Best-effort cleanup.
                }
            }

            throw;
        }
    }
}
