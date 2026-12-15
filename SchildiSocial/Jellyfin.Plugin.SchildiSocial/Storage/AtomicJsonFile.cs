using System.Text.Json;

namespace Jellyfin.Plugin.SchildiSocial.Storage;

/// <summary>Thread-safe, crash-safe atomic JSON file store.</summary>
/// <typeparam name="TState">Serializable root state type.</typeparam>
public sealed class AtomicJsonFile<TState> : IDisposable
    where TState : class, new()
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;
    private readonly Func<TState, bool>? _upgrade;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TState? _cached;

    /// <summary>Initializes a new instance of <see cref="AtomicJsonFile{TState}"/>.</summary>
    /// <param name="pathProvider">Plugin data directory provider.</param>
    /// <param name="fileName">File name inside the data directory.</param>
    /// <param name="upgrade">Optional one-time migration run after the first load; returns true when it changed the state.</param>
    public AtomicJsonFile(IPluginDataPathProvider pathProvider, string fileName, Func<TState, bool>? upgrade = null)
    {
        _filePath = Path.Combine(pathProvider.DataDirectoryPath, fileName);
        _upgrade = upgrade;
    }

    /// <summary>Executes a read-only projection under the lock.</summary>
    public async Task<TResult> ReadAsync<TResult>(Func<TState, TResult> reader, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return reader(await EnsureLoadedAsync(ct).ConfigureAwait(false));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Executes a mutation and saves atomically when dirty.</summary>
    public async Task<TResult> UpdateAsync<TResult>(Func<TState, (TResult Result, bool Dirty)> mutator, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = await EnsureLoadedAsync(ct).ConfigureAwait(false);
            var (result, dirty) = mutator(state);
            if (dirty)
            {
                await SaveLockedAsync(state, ct).ConfigureAwait(false);
            }

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private async Task<TState> EnsureLoadedAsync(CancellationToken ct)
    {
        if (_cached is not null) return _cached;
        _cached = await LoadAsync(ct).ConfigureAwait(false);
        if (_upgrade?.Invoke(_cached) == true)
        {
            await SaveLockedAsync(_cached, ct).ConfigureAwait(false);
        }

        return _cached;
    }

    private async Task<TState> LoadAsync(CancellationToken ct)
    {
        if (!File.Exists(_filePath)) return new TState();
        try
        {
            await using var stream = File.OpenRead(_filePath);
            return await JsonSerializer.DeserializeAsync<TState>(stream, JsonOptions, ct).ConfigureAwait(false) ?? new TState();
        }
        catch
        {
            return new TState();
        }
    }

    private async Task SaveLockedAsync(TState state, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        await using (var s = File.Create(tmp))
        {
            await JsonSerializer.SerializeAsync(s, state, JsonOptions, ct).ConfigureAwait(false);
            await s.FlushAsync(ct).ConfigureAwait(false);
        }

        File.Move(tmp, _filePath, overwrite: true);
    }
}
