using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiRating.Storage;

/// <summary>
/// Persisted per-user privacy overrides. Null properties fall back to server defaults.
/// </summary>
public sealed class UserPreferencesRecord
{
    /// <summary>
    /// Gets or sets whether to share native favorites, or null for server default.
    /// </summary>
    public bool? ShareFavorites { get; set; }

    /// <summary>
    /// Gets or sets whether to share native likes, or null for server default.
    /// </summary>
    public bool? ShareLikes { get; set; }

    /// <summary>
    /// Gets or sets whether to share native dislikes, or null for server default.
    /// </summary>
    public bool? ShareDislikes { get; set; }

    /// <summary>
    /// Gets a value indicating whether all overrides are null (using server defaults).
    /// </summary>
    public bool IsEmpty => ShareFavorites is null && ShareLikes is null && ShareDislikes is null;

    /// <summary>
    /// Creates a clone of this record.
    /// </summary>
    /// <returns>Cloned record.</returns>
    public UserPreferencesRecord Clone() => new()
    {
        ShareFavorites = ShareFavorites,
        ShareLikes = ShareLikes,
        ShareDislikes = ShareDislikes
    };
}

/// <summary>
/// Persistence abstraction for per-user sharing preferences.
/// </summary>
public interface IUserPreferencesStore
{
    /// <summary>
    /// Gets a user's stored privacy overrides, or null if none exist.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>User preference overrides or null.</returns>
    Task<UserPreferencesRecord?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Gets all stored per-user privacy overrides.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary keyed by Jellyfin user ID.</returns>
    Task<IReadOnlyDictionary<Guid, UserPreferencesRecord>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves or clears a user's privacy overrides.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="record">Preference overrides to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the save operation.</returns>
    Task SetAsync(Guid userId, UserPreferencesRecord record, CancellationToken cancellationToken);
}

/// <summary>
/// Thread-safe, atomically persisted JSON store for per-user sharing preferences.
/// </summary>
public sealed class JsonUserPreferencesStore : IUserPreferencesStore, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IPluginDataPathProvider _pathProvider;
    private readonly ILogger<JsonUserPreferencesStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private Dictionary<Guid, UserPreferencesRecord>? _cache;

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonUserPreferencesStore"/> class.
    /// </summary>
    /// <param name="pathProvider">Plugin data directory provider.</param>
    /// <param name="logger">Logger instance.</param>
    public JsonUserPreferencesStore(IPluginDataPathProvider pathProvider, ILogger<JsonUserPreferencesStore> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
    }

    private string FilePath => Path.Combine(_pathProvider.DataDirectoryPath, "preferences.json");

    /// <inheritdoc />
    public async Task<UserPreferencesRecord?> GetAsync(Guid userId, CancellationToken cancellationToken)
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
    public async Task<IReadOnlyDictionary<Guid, UserPreferencesRecord>> GetAllAsync(CancellationToken cancellationToken)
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
    public async Task SetAsync(Guid userId, UserPreferencesRecord record, CancellationToken cancellationToken)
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
    public void Dispose()
    {
        _lock.Dispose();
    }

    private async Task<Dictionary<Guid, UserPreferencesRecord>> EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        var path = FilePath;
        if (!File.Exists(path))
        {
            _cache = new Dictionary<Guid, UserPreferencesRecord>();
            return _cache;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var loaded = await JsonSerializer
                .DeserializeAsync<Dictionary<Guid, UserPreferencesRecord>>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
            _cache = loaded ?? new Dictionary<Guid, UserPreferencesRecord>();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read preferences store at {FilePath}; using server defaults.", path);
            _cache = new Dictionary<Guid, UserPreferencesRecord>();
        }

        return _cache;
    }

    private async Task PersistAsync(Dictionary<Guid, UserPreferencesRecord> dict, CancellationToken cancellationToken)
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
                    // Best-effort cleanup of temp file.
                }
            }

            throw;
        }
    }
}
