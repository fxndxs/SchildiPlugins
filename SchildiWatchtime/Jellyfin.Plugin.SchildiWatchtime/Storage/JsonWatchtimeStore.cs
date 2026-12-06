using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiWatchtime.Storage;

/// <summary>
/// Thread-safe, atomically persisted JSON store partitioned by year (<c>daily-YYYY.json</c>)
/// and month (<c>sessions-YYYY-MM.json</c>) in Jellyfin's official plugin data folder.
/// </summary>
public sealed class JsonWatchtimeStore : IWatchtimeStore, IDisposable
{
    private const string DailyPrefix = "daily-";
    private const string SessionPrefix = "sessions-";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IPluginDataPathProvider _pathProvider;
    private readonly ILogger<JsonWatchtimeStore> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private readonly Dictionary<int, List<DailyWatchtimeBucketRecord>> _dailyCache = new();
    private readonly Dictionary<string, List<WatchtimeSessionRecord>> _sessionCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonWatchtimeStore"/> class.
    /// </summary>
    /// <param name="pathProvider">Plugin data directory provider.</param>
    /// <param name="logger">Logger instance.</param>
    public JsonWatchtimeStore(IPluginDataPathProvider pathProvider, ILogger<JsonWatchtimeStore> logger)
    {
        _pathProvider = pathProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task AddDailyDeltasAsync(
        IReadOnlyCollection<DailyWatchtimeDelta> deltas,
        CancellationToken cancellationToken)
    {
        if (deltas.Count == 0)
        {
            return;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var byYear = deltas
                .Where(d => d.AddedSeconds > 0 || d.AddedSessionCount > 0)
                .GroupBy(d => d.UtcDate.Year);

            foreach (var group in byYear)
            {
                var year = group.Key;
                var list = await EnsureDailyYearLoadedAsync(year, cancellationToken).ConfigureAwait(false);
                var dirty = false;

                foreach (var delta in group)
                {
                    var dateKey = delta.UtcDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var existing = list.FirstOrDefault(b =>
                        b.UserId == delta.UserId
                        && string.Equals(b.Date, dateKey, StringComparison.Ordinal)
                        && string.Equals(b.ItemType, delta.ItemType, StringComparison.OrdinalIgnoreCase));

                    if (existing is null)
                    {
                        list.Add(new DailyWatchtimeBucketRecord
                        {
                            UserId = delta.UserId,
                            Date = dateKey,
                            ItemType = delta.ItemType,
                            Seconds = Math.Max(0, delta.AddedSeconds),
                            SessionCount = Math.Max(0, delta.AddedSessionCount)
                        });
                    }
                    else
                    {
                        existing.Seconds += Math.Max(0, delta.AddedSeconds);
                        existing.SessionCount += Math.Max(0, delta.AddedSessionCount);
                    }

                    dirty = true;
                }

                if (dirty)
                {
                    await PersistFileAsync(GetDailyFilePath(year), list, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task UpsertSessionAsync(WatchtimeSessionRecord session, CancellationToken cancellationToken)
    {
        var monthKey = FormatMonthKey(session.StartedAtUtc);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var list = await EnsureSessionMonthLoadedAsync(monthKey, cancellationToken).ConfigureAwait(false);
            var idx = list.FindIndex(s => s.Id == session.Id);
            var copy = session.Clone();
            if (idx >= 0)
            {
                list[idx] = copy;
            }
            else
            {
                list.Add(copy);
            }

            await PersistFileAsync(GetSessionFilePath(monthKey), list, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DailyWatchtimeBucketRecord>> GetDailyBucketsAsync(
        Guid userId,
        DateOnly fromUtcDate,
        DateOnly toUtcDate,
        CancellationToken cancellationToken)
    {
        if (toUtcDate < fromUtcDate)
        {
            return [];
        }

        var fromKey = fromUtcDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toKey = toUtcDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = new List<DailyWatchtimeBucketRecord>();
            for (var year = fromUtcDate.Year; year <= toUtcDate.Year; year++)
            {
                if (!DailyYearExistsOrCached(year))
                {
                    continue;
                }

                var list = await EnsureDailyYearLoadedAsync(year, cancellationToken).ConfigureAwait(false);
                foreach (var bucket in list)
                {
                    if (bucket.UserId != userId)
                    {
                        continue;
                    }

                    if (string.CompareOrdinal(bucket.Date, fromKey) < 0 || string.CompareOrdinal(bucket.Date, toKey) > 0)
                    {
                        continue;
                    }

                    if (bucket.EffectiveSeconds <= 0)
                    {
                        continue;
                    }

                    result.Add(bucket.Clone());
                }
            }

            return result;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WatchtimeSessionRecord>> GetSessionsAsync(
        Guid userId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var monthKeys = DiscoverSessionMonthKeys(fromUtc, toUtc);
            var result = new List<WatchtimeSessionRecord>();

            foreach (var monthKey in monthKeys)
            {
                var list = await EnsureSessionMonthLoadedAsync(monthKey, cancellationToken).ConfigureAwait(false);
                foreach (var session in list)
                {
                    if (session.UserId != userId)
                    {
                        continue;
                    }

                    if (fromUtc.HasValue && session.EndedAtUtc < fromUtc.Value)
                    {
                        continue;
                    }

                    if (toUtc.HasValue && session.StartedAtUtc > toUtc.Value)
                    {
                        continue;
                    }

                    result.Add(session.Clone());
                }
            }

            result.Sort((a, b) => b.StartedAtUtc.CompareTo(a.StartedAtUtc));
            return result;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<int> ReplaceBackfillAsync(
        IReadOnlyCollection<DailyWatchtimeDelta> backfillDeltas,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var touchedYears = new HashSet<int>(DiscoverDailyYears());
            foreach (var d in backfillDeltas)
            {
                touchedYears.Add(d.UtcDate.Year);
            }

            var groupedByYear = backfillDeltas
                .Where(d => d.AddedSeconds > 0)
                .GroupBy(d => d.UtcDate.Year)
                .ToDictionary(g => g.Key, g => g.ToList());

            var populatedBuckets = 0;

            foreach (var year in touchedYears)
            {
                var list = await EnsureDailyYearLoadedAsync(year, cancellationToken).ConfigureAwait(false);
                var dirty = false;

                // Reset all previous backfill values first so re-running is strictly idempotent.
                for (var i = list.Count - 1; i >= 0; i--)
                {
                    if (list[i].BackfillSeconds > 0 || list[i].BackfillSessionCount > 0)
                    {
                        list[i].BackfillSeconds = 0;
                        list[i].BackfillSessionCount = 0;
                        dirty = true;
                    }

                    if (list[i].Seconds <= 0 && list[i].BackfillSeconds <= 0)
                    {
                        list.RemoveAt(i);
                        dirty = true;
                    }
                }

                if (groupedByYear.TryGetValue(year, out var yearDeltas))
                {
                    foreach (var delta in yearDeltas)
                    {
                        var dateKey = delta.UtcDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        var existing = list.FirstOrDefault(b =>
                            b.UserId == delta.UserId
                            && string.Equals(b.Date, dateKey, StringComparison.Ordinal)
                            && string.Equals(b.ItemType, delta.ItemType, StringComparison.OrdinalIgnoreCase));

                        if (existing is not null)
                        {
                            // Never stack backfill on top of live-tracked seconds for the same user/day/type.
                            if (existing.Seconds > 0)
                            {
                                continue;
                            }

                            existing.BackfillSeconds += delta.AddedSeconds;
                            existing.BackfillSessionCount += Math.Max(0, delta.AddedSessionCount);
                            dirty = true;
                            populatedBuckets++;
                        }
                        else
                        {
                            list.Add(new DailyWatchtimeBucketRecord
                            {
                                UserId = delta.UserId,
                                Date = dateKey,
                                ItemType = delta.ItemType,
                                Seconds = 0,
                                BackfillSeconds = delta.AddedSeconds,
                                SessionCount = 0,
                                BackfillSessionCount = Math.Max(0, delta.AddedSessionCount)
                            });
                            dirty = true;
                            populatedBuckets++;
                        }
                    }
                }

                if (dirty)
                {
                    if (list.Count == 0)
                    {
                        DeleteFileIfExists(GetDailyFilePath(year));
                        _dailyCache.Remove(year);
                    }
                    else
                    {
                        await PersistFileAsync(GetDailyFilePath(year), list, cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            return populatedBuckets;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<(int RemovedDailyEntries, int RemovedSessions)> ClearUserHistoryAsync(
        Guid userId,
        bool onlyBackfill,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var removedDaily = 0;
            var removedSessions = 0;

            foreach (var year in DiscoverDailyYears())
            {
                var list = await EnsureDailyYearLoadedAsync(year, cancellationToken).ConfigureAwait(false);
                var dirty = false;

                for (var i = list.Count - 1; i >= 0; i--)
                {
                    var bucket = list[i];
                    if (bucket.UserId != userId)
                    {
                        continue;
                    }

                    if (onlyBackfill)
                    {
                        if (bucket.BackfillSeconds > 0 || bucket.BackfillSessionCount > 0)
                        {
                            bucket.BackfillSeconds = 0;
                            bucket.BackfillSessionCount = 0;
                            removedDaily++;
                            dirty = true;
                            if (bucket.Seconds <= 0)
                            {
                                list.RemoveAt(i);
                            }
                        }
                    }
                    else
                    {
                        list.RemoveAt(i);
                        removedDaily++;
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    if (list.Count == 0)
                    {
                        DeleteFileIfExists(GetDailyFilePath(year));
                        _dailyCache.Remove(year);
                    }
                    else
                    {
                        await PersistFileAsync(GetDailyFilePath(year), list, cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            foreach (var monthKey in DiscoverSessionMonthKeys(null, null))
            {
                var list = await EnsureSessionMonthLoadedAsync(monthKey, cancellationToken).ConfigureAwait(false);
                var before = list.Count;
                list.RemoveAll(s =>
                    s.UserId == userId
                    && (!onlyBackfill || string.Equals(s.Source, WatchtimeSources.NativeBackfill, StringComparison.OrdinalIgnoreCase)));
                var diff = before - list.Count;

                if (diff > 0)
                {
                    removedSessions += diff;
                    if (list.Count == 0)
                    {
                        DeleteFileIfExists(GetSessionFilePath(monthKey));
                        _sessionCache.Remove(monthKey);
                    }
                    else
                    {
                        await PersistFileAsync(GetSessionFilePath(monthKey), list, cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            return (removedDaily, removedSessions);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <inheritdoc />
    public async Task<int> PruneSessionsOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var removedTotal = 0;
            foreach (var monthKey in DiscoverSessionMonthKeys(null, null))
            {
                var list = await EnsureSessionMonthLoadedAsync(monthKey, cancellationToken).ConfigureAwait(false);
                var before = list.Count;
                list.RemoveAll(s => s.EndedAtUtc < cutoffUtc);
                var diff = before - list.Count;

                if (diff > 0)
                {
                    removedTotal += diff;
                    if (list.Count == 0)
                    {
                        DeleteFileIfExists(GetSessionFilePath(monthKey));
                        _sessionCache.Remove(monthKey);
                    }
                    else
                    {
                        await PersistFileAsync(GetSessionFilePath(monthKey), list, cancellationToken).ConfigureAwait(false);
                    }
                }
            }

            return removedTotal;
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

    private string GetDailyFilePath(int year) =>
        Path.Combine(_pathProvider.DataDirectoryPath, $"{DailyPrefix}{year:D4}.json");

    private string GetSessionFilePath(string monthKey) =>
        Path.Combine(_pathProvider.DataDirectoryPath, $"{SessionPrefix}{monthKey}.json");

    private static string FormatMonthKey(DateTimeOffset utc) =>
        utc.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private bool DailyYearExistsOrCached(int year) =>
        _dailyCache.ContainsKey(year) || File.Exists(GetDailyFilePath(year));

    private List<int> DiscoverDailyYears()
    {
        var years = new HashSet<int>(_dailyCache.Keys);
        var dir = _pathProvider.DataDirectoryPath;
        if (Directory.Exists(dir))
        {
            foreach (var file in Directory.EnumerateFiles(dir, $"{DailyPrefix}*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (name.Length == DailyPrefix.Length + 4
                    && int.TryParse(name.AsSpan(DailyPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var year))
                {
                    years.Add(year);
                }
            }
        }

        return years.OrderBy(y => y).ToList();
    }

    private List<string> DiscoverSessionMonthKeys(DateTimeOffset? fromUtc, DateTimeOffset? toUtc)
    {
        var keys = new HashSet<string>(_sessionCache.Keys, StringComparer.Ordinal);
        var dir = _pathProvider.DataDirectoryPath;
        if (Directory.Exists(dir))
        {
            foreach (var file in Directory.EnumerateFiles(dir, $"{SessionPrefix}*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (name.Length == SessionPrefix.Length + 7)
                {
                    keys.Add(name[SessionPrefix.Length..]);
                }
            }
        }

        // Pad lower bound by 1 month so sessions starting late in the prior month and ending inside [fromUtc, toUtc] are included.
        var minKey = fromUtc.HasValue
            ? FormatMonthKey(fromUtc.Value.AddMonths(-1))
            : null;
        var maxKey = toUtc.HasValue
            ? FormatMonthKey(toUtc.Value)
            : null;

        return keys
            .Where(k =>
                (minKey is null || string.CompareOrdinal(k, minKey) >= 0)
                && (maxKey is null || string.CompareOrdinal(k, maxKey) <= 0))
            .OrderByDescending(k => k, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<List<DailyWatchtimeBucketRecord>> EnsureDailyYearLoadedAsync(int year, CancellationToken cancellationToken)
    {
        if (_dailyCache.TryGetValue(year, out var cached))
        {
            return cached;
        }

        var loaded = await LoadFileAsync<List<DailyWatchtimeBucketRecord>>(GetDailyFilePath(year), cancellationToken)
            .ConfigureAwait(false);
        var list = loaded ?? [];
        _dailyCache[year] = list;
        return list;
    }

    private async Task<List<WatchtimeSessionRecord>> EnsureSessionMonthLoadedAsync(string monthKey, CancellationToken cancellationToken)
    {
        if (_sessionCache.TryGetValue(monthKey, out var cached))
        {
            return cached;
        }

        var loaded = await LoadFileAsync<List<WatchtimeSessionRecord>>(GetSessionFilePath(monthKey), cancellationToken)
            .ConfigureAwait(false);
        var list = loaded ?? [];
        _sessionCache[monthKey] = list;
        return list;
    }

    private async Task<T?> LoadFileAsync<T>(string path, CancellationToken cancellationToken)
        where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            _logger.LogWarning(ex, "Failed to read watch time store file at {FilePath}; starting with empty data.", path);
            return null;
        }
    }

    private async Task PersistFileAsync<T>(string targetPath, T payload, CancellationToken cancellationToken)
    {
        var directory = _pathProvider.DataDirectoryPath;
        Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(directory, $"{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, payload, JsonOptions, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch
        {
            DeleteFileIfExists(tempPath);
            throw;
        }
    }

    private static void DeleteFileIfExists(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
