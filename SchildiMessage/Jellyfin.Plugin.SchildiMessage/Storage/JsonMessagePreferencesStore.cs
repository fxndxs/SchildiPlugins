using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiMessage.Storage;

/// <summary>
/// Persistence contract for per-user messaging privacy preferences.
/// </summary>
public interface IMessagePreferencesStore
{
    /// <summary>
    /// Gets the saved preference overrides for a single user, or <see langword="null"/> if using server defaults.
    /// </summary>
    Task<MessageUserPreferencesRecord?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns all persisted per-user preference overrides.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, MessageUserPreferencesRecord>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves or clears preference overrides for a user.
    /// </summary>
    Task SetAsync(Guid userId, MessageUserPreferencesRecord record, CancellationToken cancellationToken);
}

/// <summary>
/// Thread-safe, atomically persisted JSON store for per-user messaging preferences.
/// </summary>
public sealed class JsonMessagePreferencesStore : IMessagePreferencesStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IPluginDataPathProvider _pathProvider;
    private readonly ILogger<JsonMessagePreferencesStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private Dictionary<Guid, MessageUserPreferencesRecord>? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonMessagePreferencesStore"/> class.
    /// </summary>
    public JsonMessagePreferencesStore(
        IPluginDataPathProvider pathProvider,
        ILogger<JsonMessagePreferencesStore> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
    }

    private string FilePath => Path.Combine(_pathProvider.DataDirectoryPath, "preferences.json");

    /// <inheritdoc />
    public async Task<MessageUserPreferencesRecord?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return dict.TryGetValue(userId, out var pref) ? pref.Clone() : null;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, MessageUserPreferencesRecord>> GetAllAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return dict.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone());
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task SetAsync(Guid userId, MessageUserPreferencesRecord record, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var dict = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            if (record.IsEmpty)
            {
                dict.Remove(userId);
            }
            else
            {
                dict[userId] = record.Clone();
            }

            await PersistAsync(dict, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _lock.Dispose();

    private async Task<Dictionary<Guid, MessageUserPreferencesRecord>> EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        var path = FilePath;
        if (!File.Exists(path))
        {
            _cache = new Dictionary<Guid, MessageUserPreferencesRecord>();
            return _cache;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var loaded = await JsonSerializer
                .DeserializeAsync<Dictionary<Guid, MessageUserPreferencesRecord>>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            _cache = loaded ?? new Dictionary<Guid, MessageUserPreferencesRecord>();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read SchildiMessage preferences at {FilePath}; using defaults.", path);
            _cache = new Dictionary<Guid, MessageUserPreferencesRecord>();
        }

        return _cache;
    }

    private async Task PersistAsync(
        Dictionary<Guid, MessageUserPreferencesRecord> dict,
        CancellationToken cancellationToken)
    {
        var directory = _pathProvider.DataDirectoryPath;
        Directory.CreateDirectory(directory);

        var targetPath = FilePath;
        var tempPath = Path.Combine(directory, $"preferences.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, dict, JsonOptions, cancellationToken).ConfigureAwait(false);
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
