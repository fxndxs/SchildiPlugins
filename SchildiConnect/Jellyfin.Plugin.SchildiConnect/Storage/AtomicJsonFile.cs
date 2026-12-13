using System.Text.Json;

namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>
/// Thread-safe, crash-safe atomic JSON file container using a <see cref="SemaphoreSlim"/> and atomic temp-file swap.
/// </summary>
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
    private readonly SemaphoreSlim _gate = new(1, 1);
    private TState? _cached;

    /// <summary>Initializes a new instance of <see cref="AtomicJsonFile{TState}"/>.</summary>
    public AtomicJsonFile(IPluginDataPathProvider pathProvider, string fileName)
    {
        ArgumentNullException.ThrowIfNull(pathProvider);
        _filePath = Path.Combine(pathProvider.DataDirectoryPath, fileName);
    }

    /// <summary>Executes a read-only projection under the file lock.</summary>
    public async Task<TResult> ReadAsync<TResult>(Func<TState, TResult> reader, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            return reader(state);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Executes a state mutation under the lock and persists atomically when <paramref name="mutator"/> returns true.</summary>
    public async Task<TResult> UpdateAsync<TResult>(
        Func<TState, (TResult Result, bool Dirty)> mutator,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var state = await EnsureLoadedAsync(cancellationToken).ConfigureAwait(false);
            var (result, dirty) = mutator(state);
            if (dirty)
            {
                await SaveLockedAsync(state, cancellationToken).ConfigureAwait(false);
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

    private async Task<TState> EnsureLoadedAsync(CancellationToken cancellationToken)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        if (!File.Exists(_filePath))
        {
            _cached = new TState();
            return _cached;
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            _cached = await JsonSerializer.DeserializeAsync<TState>(stream, JsonOptions, cancellationToken).ConfigureAwait(false)
                ?? new TState();
        }
        catch
        {
            _cached = new TState();
        }

        return _cached;
    }

    private async Task SaveLockedAsync(TState state, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, state, JsonOptions, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        File.Move(tempPath, _filePath, overwrite: true);
    }
}
