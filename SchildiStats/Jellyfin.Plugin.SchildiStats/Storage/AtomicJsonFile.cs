using System.Text.Json;

namespace Jellyfin.Plugin.SchildiStats.Storage;

/// <summary>Thread-safe, crash-safe atomic JSON file container.</summary>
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
        _filePath = Path.Combine(pathProvider.DataDirectoryPath, fileName);
    }

    /// <summary>Executes a read-only projection under lock.</summary>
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

    /// <summary>Executes a state mutation and persists atomically when dirty.</summary>
    public async Task<TResult> UpdateAsync<TResult>(Func<TState, (TResult Result, bool Dirty)> mutator, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var state = await EnsureLoadedAsync(ct).ConfigureAwait(false);
            var (result, dirty) = mutator(state);
            if (dirty) await SaveLockedAsync(state, ct).ConfigureAwait(false);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Gets the whole state as JSON, exactly as it is stored.</summary>
    public Task<byte[]> ExportAsync(CancellationToken ct) =>
        ReadAsync(s => JsonSerializer.SerializeToUtf8Bytes(s, JsonOptions), ct);

    /// <summary>
    /// Replaces the whole state with <paramref name="json"/> after <paramref name="validate"/> accepted it;
    /// the previous file is kept next to it as <c>.before-restore</c>.
    /// </summary>
    /// <exception cref="JsonException">The JSON is invalid or rejected.</exception>
    public async Task ReplaceAsync(byte[] json, Func<JsonElement, bool> validate, CancellationToken ct)
    {
        using (var doc = JsonDocument.Parse(json))
        {
            if (!validate(doc.RootElement)) throw new JsonException("Not a matching export file.");
        }

        var state = JsonSerializer.Deserialize<TState>(json, JsonOptions) ?? throw new JsonException("Empty file.");
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (File.Exists(_filePath)) File.Copy(_filePath, $"{_filePath}.before-restore", overwrite: true);
            await SaveLockedAsync(state, ct).ConfigureAwait(false);
            _cached = state;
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
        if (!File.Exists(_filePath)) return _cached = new TState();
        try
        {
            await using var stream = File.OpenRead(_filePath);
            return _cached = await JsonSerializer.DeserializeAsync<TState>(stream, JsonOptions, ct).ConfigureAwait(false) ?? new TState();
        }
        catch
        {
            return _cached = new TState();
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
