namespace Jellyfin.Plugin.SchildiSocial.Storage;

/// <summary>Persistence for per-user sharing preferences.</summary>
public interface ISocialPreferencesStore
{
    /// <summary>Gets all saved preference records keyed by user ID.</summary>
    Task<IReadOnlyDictionary<Guid, UserSocialPreferencesRecord>> GetAllAsync(CancellationToken ct);

    /// <summary>Saves a user's preference overrides.</summary>
    Task SaveAsync(UserSocialPreferencesRecord record, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="ISocialPreferencesStore"/>.</summary>
public sealed class JsonSocialPreferencesStore : ISocialPreferencesStore, IDisposable
{
    private readonly AtomicJsonFile<PrefsFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonSocialPreferencesStore"/>.</summary>
    public JsonSocialPreferencesStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<PrefsFileState>(pathProvider, "preferences.json");
    }

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, UserSocialPreferencesRecord>> GetAllAsync(CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyDictionary<Guid, UserSocialPreferencesRecord>>(
            s => s.Preferences.ToDictionary(p => p.UserId), ct);

    /// <inheritdoc />
    public Task SaveAsync(UserSocialPreferencesRecord record, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Preferences.RemoveAll(p => p.UserId == record.UserId);
            s.Preferences.Add(record);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class PrefsFileState
    {
        public List<UserSocialPreferencesRecord> Preferences { get; set; } = [];
    }
}
