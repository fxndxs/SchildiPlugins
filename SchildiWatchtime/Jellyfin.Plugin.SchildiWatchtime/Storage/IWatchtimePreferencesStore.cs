namespace Jellyfin.Plugin.SchildiWatchtime.Storage;

/// <summary>
/// Persisted per-user watch time tracking preference override.
/// Null properties fall back to server defaults.
/// </summary>
public sealed class WatchtimeUserPreferencesRecord
{
    /// <summary>
    /// Gets or sets whether watch time tracking is enabled for this user, or null for server default.
    /// </summary>
    public bool? TrackingEnabled { get; set; }

    /// <summary>
    /// Gets a value indicating whether all overrides are null.
    /// </summary>
    public bool IsEmpty => TrackingEnabled is null;

    /// <summary>
    /// Creates a clone of this record.
    /// </summary>
    /// <returns>Cloned record.</returns>
    public WatchtimeUserPreferencesRecord Clone() => new()
    {
        TrackingEnabled = TrackingEnabled
    };
}

/// <summary>
/// Persistence abstraction for per-user watch time tracking preferences.
/// </summary>
public interface IWatchtimePreferencesStore
{
    /// <summary>
    /// Gets a user's stored tracking override, or null if none exists.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>User preference override or null.</returns>
    Task<WatchtimeUserPreferencesRecord?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Gets all stored per-user tracking overrides.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Dictionary keyed by Jellyfin user ID.</returns>
    Task<IReadOnlyDictionary<Guid, WatchtimeUserPreferencesRecord>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves or clears a user's tracking override.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="record">Preference override to persist.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the save operation.</returns>
    Task SetAsync(Guid userId, WatchtimeUserPreferencesRecord record, CancellationToken cancellationToken);
}
