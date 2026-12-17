using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Exposes unflushed live deltas for ongoing playback sessions.</summary>
public interface ILiveWatchtimeProvider
{
    /// <summary>Gets unflushed deltas for <paramref name="userId"/>.</summary>
    IReadOnlyList<DailyWatchtimeDelta> GetUnflushedDeltas(Guid userId);
}

/// <summary>Hooks Jellyfin's <see cref="ISessionManager"/> to track active playback time cleanly.</summary>
public sealed class PlaybackSessionTracker : IHostedService, ILiveWatchtimeProvider, IDisposable
{
    private const int PeriodicFlushThresholdSeconds = 60;
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(30);

    private readonly ISessionManager _sessionManager;
    private readonly IStatsStore _store;
    private readonly IStatsConfigurationProvider _config;
    private readonly ILogger<PlaybackSessionTracker> _logger;
    private readonly TimeProvider _time;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<(string SessionId, Guid UserId), ActivePlaybackSession> _active = [];
    private ITimer? _sweepTimer;
    private bool _subscribed;
    private bool _disposed;

    /// <summary>Initializes a new instance of <see cref="PlaybackSessionTracker"/>.</summary>
    public PlaybackSessionTracker(
        ISessionManager sessionManager,
        IStatsStore store,
        IStatsConfigurationProvider config,
        ILogger<PlaybackSessionTracker> logger)
        : this(sessionManager, store, config, logger, TimeProvider.System)
    {
    }

    internal PlaybackSessionTracker(
        ISessionManager sessionManager,
        IStatsStore store,
        IStatsConfigurationProvider config,
        ILogger<PlaybackSessionTracker> logger,
        TimeProvider time)
    {
        _sessionManager = sessionManager;
        _store = store;
        _config = config;
        _logger = logger;
        _time = time;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken ct)
    {
        if (!_subscribed)
        {
            _sessionManager.PlaybackStart += OnPlaybackStart;
            _sessionManager.PlaybackProgress += OnPlaybackProgress;
            _sessionManager.PlaybackStopped += OnPlaybackStopped;
            _sessionManager.SessionEnded += OnSessionEnded;
            _subscribed = true;
        }

        _sweepTimer = _time.CreateTimer(_ => _ = RunSafelyAsync(() => SweepStaleAsync(CancellationToken.None)), null, SweepInterval, SweepInterval);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken ct)
    {
        if (_subscribed)
        {
            _sessionManager.PlaybackStart -= OnPlaybackStart;
            _sessionManager.PlaybackProgress -= OnPlaybackProgress;
            _sessionManager.PlaybackStopped -= OnPlaybackStopped;
            _sessionManager.SessionEnded -= OnSessionEnded;
            _subscribed = false;
        }

        if (_sweepTimer is not null)
        {
            await _sweepTimer.DisposeAsync().ConfigureAwait(false);
            _sweepTimer = null;
        }

        await FlushAllAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public IReadOnlyList<DailyWatchtimeDelta> GetUnflushedDeltas(Guid userId)
    {
        if (_disposed || !_gate.Wait(TimeSpan.FromMilliseconds(200))) return [];
        try
        {
            var minSec = _config.Current.GetEffectiveMinPlaybackSeconds();
            return _active.Values
                .Where(t => t.UserId == userId)
                .SelectMany(t => t.PeekUnflushedDeltas(minSec))
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void OnPlaybackStart(object? sender, PlaybackProgressEventArgs e) =>
        _ = RunSafelyAsync(() => HandleProgressAsync(e, isStart: true));

    private void OnPlaybackProgress(object? sender, PlaybackProgressEventArgs e) =>
        _ = RunSafelyAsync(() => HandleProgressAsync(e, isStart: false));

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs e) =>
        _ = RunSafelyAsync(() => HandleStopAsync(e.Session?.Id, e.PlayedToCompletion ? e.Item?.Id : null));

    private void OnSessionEnded(object? sender, SessionEventArgs e) =>
        _ = RunSafelyAsync(() => HandleStopAsync(e.SessionInfo?.Id));

    internal async Task HandleProgressAsync(PlaybackProgressEventArgs e, bool isStart)
    {
        var cfg = _config.Current;
        if (!cfg.EnableTracking || e.Session is null || string.IsNullOrEmpty(e.Session.Id) || e.Item is null)
        {
            return;
        }

        var userIds = CollectUserIds(e, cfg.TrackAdditionalUsers);
        if (userIds.Count == 0) return;

        var prefs = await _store.GetAllPreferencesAsync(CancellationToken.None).ConfigureAwait(false);
        var now = _time.GetUtcNow();
        var maxStep = TimeSpan.FromSeconds(cfg.GetEffectiveStaleTimeoutSeconds());
        var minSec = cfg.GetEffectiveMinPlaybackSeconds();

        var deltasToFlush = new List<DailyWatchtimeDelta>();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (var uid in userIds)
            {
                if (cfg.AllowUserPrivacyOverrides && prefs.TryGetValue(uid, out var p) && p.TrackingEnabled == false)
                {
                    continue;
                }

                var key = (e.Session.Id, uid);
                if (isStart || !_active.TryGetValue(key, out var tracker) || tracker.ItemId != e.Item.Id)
                {
                    if (_active.Remove(key, out var prev))
                    {
                        await FinalizeTrackerLockedAsync(prev, now, minSec, deltasToFlush).ConfigureAwait(false);
                    }

                    var ep = e.Item as Episode;
                    tracker = new ActivePlaybackSession(
                        uid,
                        e.Item.Id,
                        e.Item.Name ?? string.Empty,
                        StatsCategoryHelper.ClassifyKind(e.Item),
                        ep is not null && ep.SeriesId != Guid.Empty ? ep.SeriesId : null,
                        ep?.SeriesName,
                        e.Item.Genres?.ToList() ?? [],
                        e.Session.Client,
                        now,
                        e.IsPaused);
                    _active[key] = tracker;
                }
                else
                {
                    tracker.Advance(now, e.IsPaused, maxStep);
                    if (tracker.PendingTotalSeconds >= PeriodicFlushThresholdSeconds)
                    {
                        deltasToFlush.AddRange(tracker.TakeFlushDeltas(minSec));
                    }
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        if (deltasToFlush.Count > 0)
        {
            await _store.ApplyDeltasAsync(deltasToFlush, CancellationToken.None).ConfigureAwait(false);
        }
    }

    internal async Task HandleStopAsync(string? sessionId, Guid? completedItemId = null)
    {
        if (string.IsNullOrEmpty(sessionId)) return;
        var now = _time.GetUtcNow();
        var minSec = _config.Current.GetEffectiveMinPlaybackSeconds();
        var deltas = new List<DailyWatchtimeDelta>();

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            var keys = _active.Keys.Where(k => k.SessionId == sessionId).ToList();
            foreach (var key in keys)
            {
                if (_active.Remove(key, out var tracker))
                {
                    await FinalizeTrackerLockedAsync(tracker, now, minSec, deltas, tracker.ItemId == completedItemId).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        if (deltas.Count > 0)
        {
            await _store.ApplyDeltasAsync(deltas, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task SweepStaleAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var staleLimit = TimeSpan.FromSeconds(_config.Current.GetEffectiveStaleTimeoutSeconds());
        var minSec = _config.Current.GetEffectiveMinPlaybackSeconds();
        var deltas = new List<DailyWatchtimeDelta>();

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var staleKeys = _active.Where(kvp => (now - kvp.Value.LastEventUtc) > staleLimit).Select(kvp => kvp.Key).ToList();
            foreach (var key in staleKeys)
            {
                if (_active.Remove(key, out var tracker))
                {
                    await FinalizeTrackerLockedAsync(tracker, tracker.LastEventUtc, minSec, deltas).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _gate.Release();
        }

        if (deltas.Count > 0)
        {
            await _store.ApplyDeltasAsync(deltas, ct).ConfigureAwait(false);
        }
    }

    private async Task FlushAllAsync(CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        var minSec = _config.Current.GetEffectiveMinPlaybackSeconds();
        var deltas = new List<DailyWatchtimeDelta>();
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var tracker in _active.Values)
            {
                await FinalizeTrackerLockedAsync(tracker, now, minSec, deltas).ConfigureAwait(false);
            }

            _active.Clear();
        }
        finally
        {
            _gate.Release();
        }

        if (deltas.Count > 0)
        {
            await _store.ApplyDeltasAsync(deltas, ct).ConfigureAwait(false);
        }
    }

    private async Task FinalizeTrackerLockedAsync(
        ActivePlaybackSession tracker,
        DateTimeOffset endUtc,
        int minSec,
        List<DailyWatchtimeDelta> deltas,
        bool reachedEnd = false)
    {
        tracker.Advance(endUtc, isPaused: true, TimeSpan.FromSeconds(_config.Current.GetEffectiveStaleTimeoutSeconds()));
        if (tracker.TotalActiveSeconds < minSec) return;
        deltas.AddRange(tracker.TakeFlushDeltas(minSec));
        await _store.AddSessionAsync(tracker.ToCompletedRecord(endUtc, reachedEnd), alsoAddDailyDelta: false, CancellationToken.None).ConfigureAwait(false);
    }

    private static List<Guid> CollectUserIds(PlaybackProgressEventArgs e, bool includeAdditional)
    {
        var ids = new List<Guid>();
        if (e.Session?.UserId is Guid primary && primary != Guid.Empty) ids.Add(primary);
        if (includeAdditional && e.Users is not null)
        {
            foreach (var u in e.Users)
            {
                if (u is not null && u.Id != Guid.Empty && !ids.Contains(u.Id)) ids.Add(u.Id);
            }
        }

        return ids;
    }

    private async Task RunSafelyAsync(Func<Task> action)
    {
        try { await action().ConfigureAwait(false); }
        catch (Exception ex) { _logger.LogDebug(ex, "SchildiStats tracker error."); }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _disposed = true;
        _sweepTimer?.Dispose();
        _gate.Dispose();
    }
}
