using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiWatchtime.Services;

/// <summary>
/// Exposes unflushed in-memory active playback deltas so reports reflect ongoing playback in real time.
/// </summary>
public interface ILiveWatchtimeProvider
{
    /// <summary>
    /// Returns unflushed daily deltas for active sessions of <paramref name="userId"/> that have crossed the minimum duration threshold.
    /// </summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <returns>List of unflushed deltas.</returns>
    IReadOnlyList<DailyWatchtimeDelta> GetUnflushedDeltas(Guid userId);
}

/// <summary>
/// Hosted service that hooks into Jellyfin's native <see cref="ISessionManager"/> playback events
/// (<c>PlaybackStart</c>, <c>PlaybackProgress</c>, <c>PlaybackStopped</c>, <c>SessionEnded</c>) to track
/// accurate, unpaused wall-clock watch time across all Jellyfin clients.
/// </summary>
public sealed class PlaybackWatchtimeTracker : IHostedService, ILiveWatchtimeProvider, IDisposable
{
    private const int PeriodicFlushThresholdSeconds = 60;
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(30);

    private readonly ISessionManager _sessionManager;
    private readonly IWatchtimeStore _store;
    private readonly IWatchtimePreferencesStore _preferencesStore;
    private readonly IWatchtimeConfigurationProvider _configProvider;
    private readonly ILogger<PlaybackWatchtimeTracker> _logger;
    private readonly TimeProvider _timeProvider;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<TrackerKey, ActivePlaybackTracker> _activeTrackers = new();
    private ITimer? _sweepTimer;
    private bool _subscribed;
    private bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaybackWatchtimeTracker"/> class.
    /// </summary>
    public PlaybackWatchtimeTracker(
        ISessionManager sessionManager,
        IWatchtimeStore store,
        IWatchtimePreferencesStore preferencesStore,
        IWatchtimeConfigurationProvider configProvider,
        ILogger<PlaybackWatchtimeTracker> logger)
        : this(sessionManager, store, preferencesStore, configProvider, logger, TimeProvider.System)
    {
    }

    internal PlaybackWatchtimeTracker(
        ISessionManager sessionManager,
        IWatchtimeStore store,
        IWatchtimePreferencesStore preferencesStore,
        IWatchtimeConfigurationProvider configProvider,
        ILogger<PlaybackWatchtimeTracker> logger,
        TimeProvider timeProvider)
    {
        _sessionManager = sessionManager;
        _store = store;
        _preferencesStore = preferencesStore;
        _configProvider = configProvider;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Gets the number of currently tracked playback sessions (intended for diagnostics and tests).
    /// </summary>
    internal int ActiveTrackerCount => _activeTrackers.Count;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_subscribed)
        {
            _sessionManager.PlaybackStart += OnPlaybackStart;
            _sessionManager.PlaybackProgress += OnPlaybackProgress;
            _sessionManager.PlaybackStopped += OnPlaybackStopped;
            _sessionManager.SessionEnded += OnSessionEnded;
            _subscribed = true;
        }

        _sweepTimer = _timeProvider.CreateTimer(
            _ => _ = RunSafelyAsync(() => SweepStaleSessionsAsync(CancellationToken.None)),
            null,
            SweepInterval,
            SweepInterval);

        _logger.LogInformation("SchildiWatchtime playback tracker started.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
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

        await FlushAllOnShutdownAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("SchildiWatchtime playback tracker stopped.");
    }

    /// <inheritdoc />
    public IReadOnlyList<DailyWatchtimeDelta> GetUnflushedDeltas(Guid userId)
    {
        if (_disposed)
        {
            return [];
        }

        if (!_gate.Wait(TimeSpan.FromMilliseconds(250)))
        {
            return [];
        }

        try
        {
            var minSeconds = _configProvider.Current.GetEffectiveMinPlaybackSeconds();
            var deltas = new List<DailyWatchtimeDelta>();

            foreach (var tracker in _activeTrackers.Values)
            {
                if (tracker.UserId != userId || tracker.TotalActiveSeconds < minSeconds)
                {
                    continue;
                }

                var includeSessionIncrement = !tracker.HasFlushedSessionCount;
                var startDate = DateOnly.FromDateTime(tracker.StartedAtUtc.UtcDateTime);

                foreach (var kvp in tracker.PendingDailySeconds)
                {
                    if (kvp.Value <= 0)
                    {
                        continue;
                    }

                    var sessionInc = includeSessionIncrement && kvp.Key == startDate ? 1 : 0;
                    if (sessionInc > 0)
                    {
                        includeSessionIncrement = false;
                    }

                    deltas.Add(new DailyWatchtimeDelta(
                        tracker.UserId,
                        kvp.Key,
                        tracker.ItemType,
                        kvp.Value,
                        sessionInc));
                }

                if (includeSessionIncrement && tracker.TotalActiveSeconds >= minSeconds)
                {
                    deltas.Add(new DailyWatchtimeDelta(
                        tracker.UserId,
                        startDate,
                        tracker.ItemType,
                        0,
                        1));
                }
            }

            return deltas;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Processes a native <see cref="ISessionManager.PlaybackStart"/> event.
    /// </summary>
    /// <param name="e">Playback start event arguments.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the asynchronous handling.</returns>
    public async Task HandlePlaybackStartAsync(PlaybackProgressEventArgs e, CancellationToken cancellationToken = default)
    {
        var config = _configProvider.Current;
        if (!config.EnableTracking || e.Item is null)
        {
            return;
        }

        var itemType = e.Item.GetBaseItemKind().ToString();
        if (config.GetExcludedItemTypeSet().Contains(itemType))
        {
            return;
        }

        var users = await ResolveEligibleUsersAsync(e, cancellationToken).ConfigureAwait(false);
        if (users.Count == 0)
        {
            return;
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var sessionKey = ResolveSessionKey(e);
        var playSessionId = e.PlaySessionId ?? string.Empty;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var user in users)
            {
                // If this session/user was previously playing another item without sending Stopped (e.g. track skip),
                // finalize the prior tracker cleanly first.
                await FinalizeOtherTrackersForSessionUserLockedAsync(sessionKey, user.Id, e.Item.Id, playSessionId, nowUtc, cancellationToken)
                    .ConfigureAwait(false);

                var key = new TrackerKey(sessionKey, user.Id, e.Item.Id, playSessionId);
                if (_activeTrackers.TryGetValue(key, out var existing))
                {
                    existing.IsPaused = e.IsPaused;
                    existing.LastTickUtc = nowUtc;
                    existing.LastCheckInUtc = nowUtc;
                    UpdateMetadata(existing, e);
                    continue;
                }

                var tracker = CreateTracker(user.Id, e, itemType, nowUtc);
                _activeTrackers[key] = tracker;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Processes a native <see cref="ISessionManager.PlaybackProgress"/> event.
    /// </summary>
    /// <param name="e">Playback progress event arguments.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the asynchronous handling.</returns>
    public async Task HandlePlaybackProgressAsync(PlaybackProgressEventArgs e, CancellationToken cancellationToken = default)
    {
        var config = _configProvider.Current;
        if (!config.EnableTracking || e.Item is null)
        {
            return;
        }

        var itemType = e.Item.GetBaseItemKind().ToString();
        if (config.GetExcludedItemTypeSet().Contains(itemType))
        {
            return;
        }

        var users = await ResolveEligibleUsersAsync(e, cancellationToken).ConfigureAwait(false);
        if (users.Count == 0)
        {
            return;
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var sessionKey = ResolveSessionKey(e);
        var playSessionId = e.PlaySessionId ?? string.Empty;
        var maxGapSeconds = config.GetEffectiveMaxProgressGapSeconds();
        var minSeconds = config.GetEffectiveMinPlaybackSeconds();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var user in users)
            {
                var key = new TrackerKey(sessionKey, user.Id, e.Item.Id, playSessionId);
                if (!_activeTrackers.TryGetValue(key, out var tracker))
                {
                    // Progress arrived without an earlier PlaybackStart (e.g. plugin loaded mid-playback or missed start).
                    tracker = CreateTracker(user.Id, e, itemType, nowUtc);
                    tracker.IsPaused = e.IsPaused;
                    _activeTrackers[key] = tracker;
                    continue;
                }

                UpdateMetadata(tracker, e);

                if (!tracker.IsPaused && nowUtc > tracker.LastTickUtc)
                {
                    AccumulateInterval(tracker, tracker.LastTickUtc, nowUtc, maxGapSeconds);
                }

                tracker.IsPaused = e.IsPaused;
                tracker.LastTickUtc = nowUtc;
                tracker.LastCheckInUtc = nowUtc;

                var pendingSeconds = tracker.GetPendingTotalSeconds();
                if (tracker.TotalActiveSeconds >= minSeconds
                    && (pendingSeconds >= PeriodicFlushThresholdSeconds || (e.IsPaused && pendingSeconds > 0)))
                {
                    await FlushTrackerLockedAsync(tracker, isFinal: false, minSeconds, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Processes a native <see cref="ISessionManager.PlaybackStopped"/> event.
    /// </summary>
    /// <param name="e">Playback stop event arguments.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the asynchronous handling.</returns>
    public async Task HandlePlaybackStoppedAsync(PlaybackStopEventArgs e, CancellationToken cancellationToken = default)
    {
        var config = _configProvider.Current;
        var nowUtc = _timeProvider.GetUtcNow();
        var sessionKey = ResolveSessionKey(e);
        var playSessionId = e.PlaySessionId ?? string.Empty;
        var itemId = e.Item?.Id ?? Guid.Empty;
        var maxGapSeconds = config.GetEffectiveMaxProgressGapSeconds();
        var minSeconds = config.GetEffectiveMinPlaybackSeconds();

        var userIds = ExtractUserIds(e);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var matchingKeys = _activeTrackers.Keys
                .Where(k =>
                    string.Equals(k.SessionKey, sessionKey, StringComparison.Ordinal)
                    && (itemId == Guid.Empty || k.ItemId == itemId)
                    && (string.IsNullOrEmpty(playSessionId) || string.Equals(k.PlaySessionId, playSessionId, StringComparison.Ordinal))
                    && (userIds.Count == 0 || userIds.Contains(k.UserId)))
                .ToList();

            foreach (var key in matchingKeys)
            {
                if (!_activeTrackers.Remove(key, out var tracker))
                {
                    continue;
                }

                if (!tracker.IsPaused && nowUtc > tracker.LastTickUtc)
                {
                    AccumulateInterval(tracker, tracker.LastTickUtc, nowUtc, maxGapSeconds);
                }

                tracker.EndedAtUtc = nowUtc;
                if (e.PlayedToCompletion)
                {
                    tracker.Completed = true;
                }

                await FlushTrackerLockedAsync(tracker, isFinal: true, minSeconds, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Processes a native <see cref="ISessionManager.SessionEnded"/> event to close any active trackers on that session.
    /// </summary>
    /// <param name="e">Session ended event arguments.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Task representing the asynchronous handling.</returns>
    public async Task HandleSessionEndedAsync(SessionEventArgs e, CancellationToken cancellationToken = default)
    {
        var sessionId = e.SessionInfo?.Id;
        var deviceId = e.SessionInfo?.DeviceId;
        if (string.IsNullOrEmpty(sessionId) && string.IsNullOrEmpty(deviceId))
        {
            return;
        }

        var config = _configProvider.Current;
        var nowUtc = _timeProvider.GetUtcNow();
        var maxGapSeconds = config.GetEffectiveMaxProgressGapSeconds();
        var minSeconds = config.GetEffectiveMinPlaybackSeconds();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var matchingKeys = _activeTrackers.Keys
                .Where(k =>
                    (!string.IsNullOrEmpty(sessionId) && string.Equals(k.SessionKey, sessionId, StringComparison.Ordinal))
                    || (!string.IsNullOrEmpty(deviceId) && string.Equals(k.SessionKey, deviceId, StringComparison.Ordinal)))
                .ToList();

            foreach (var key in matchingKeys)
            {
                if (!_activeTrackers.Remove(key, out var tracker))
                {
                    continue;
                }

                if (!tracker.IsPaused && nowUtc > tracker.LastTickUtc)
                {
                    AccumulateInterval(tracker, tracker.LastTickUtc, nowUtc, maxGapSeconds);
                }

                tracker.EndedAtUtc = nowUtc;
                await FlushTrackerLockedAsync(tracker, isFinal: true, minSeconds, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Sweeps stale/orphaned trackers that stopped reporting check-ins and periodically flushes long-running sessions.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Number of stale trackers finalized.</returns>
    public async Task<int> SweepStaleSessionsAsync(CancellationToken cancellationToken = default)
    {
        var config = _configProvider.Current;
        var nowUtc = _timeProvider.GetUtcNow();
        var timeoutSeconds = config.GetEffectiveSessionTimeoutSeconds();
        var minSeconds = config.GetEffectiveMinPlaybackSeconds();

        var liveSessionIds = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var s in _sessionManager.Sessions ?? [])
            {
                if (!string.IsNullOrEmpty(s.Id))
                {
                    liveSessionIds.Add(s.Id);
                }
            }
        }
        catch
        {
            // Ignore transient session enumeration issues.
        }

        var finalized = 0;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var staleKeys = new List<TrackerKey>();
            foreach (var (key, tracker) in _activeTrackers)
            {
                var idleSeconds = (nowUtc - tracker.LastCheckInUtc).TotalSeconds;
                var sessionGone = liveSessionIds.Count > 0 && !liveSessionIds.Contains(key.SessionKey) && idleSeconds >= 30;
                if (idleSeconds >= timeoutSeconds || sessionGone)
                {
                    staleKeys.Add(key);
                }
                else if (tracker.TotalActiveSeconds >= minSeconds && tracker.GetPendingTotalSeconds() >= PeriodicFlushThresholdSeconds)
                {
                    await FlushTrackerLockedAsync(tracker, isFinal: false, minSeconds, cancellationToken).ConfigureAwait(false);
                }
            }

            foreach (var key in staleKeys)
            {
                if (!_activeTrackers.Remove(key, out var tracker))
                {
                    continue;
                }

                // Do NOT credit idle time after LastCheckInUtc for abandoned sessions — only flush what was already tracked.
                tracker.EndedAtUtc = tracker.LastCheckInUtc;
                await FlushTrackerLockedAsync(tracker, isFinal: true, minSeconds, cancellationToken).ConfigureAwait(false);
                finalized++;
            }
        }
        finally
        {
            _gate.Release();
        }

        return finalized;
    }

    /// <summary>
    /// Splits an active UTC playback interval across UTC calendar day boundaries and accumulates integer seconds
    /// with sub-second remainder carryover so frequent check-ins never lose fractional seconds.
    /// </summary>
    internal static void AccumulateInterval(
        ActivePlaybackTracker tracker,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        int maxGapSeconds)
    {
        if (endUtc <= startUtc)
        {
            return;
        }

        var clampedEnd = (endUtc - startUtc).TotalSeconds > maxGapSeconds
            ? startUtc.AddSeconds(maxGapSeconds)
            : endUtc;

        var cursor = startUtc;
        while (cursor < clampedEnd)
        {
            var nextMidnightUtc = new DateTimeOffset(
                cursor.UtcDateTime.Date.AddDays(1),
                TimeSpan.Zero);

            var segmentEnd = clampedEnd < nextMidnightUtc ? clampedEnd : nextMidnightUtc;
            var segmentSeconds = (segmentEnd - cursor).TotalSeconds;
            if (segmentSeconds > 0)
            {
                tracker.FractionalSeconds += segmentSeconds;
                var wholeSeconds = (int)Math.Floor(tracker.FractionalSeconds);
                if (wholeSeconds > 0)
                {
                    tracker.FractionalSeconds -= wholeSeconds;
                    var utcDay = DateOnly.FromDateTime(cursor.UtcDateTime);
                    tracker.PendingDailySeconds.TryGetValue(utcDay, out var existing);
                    tracker.PendingDailySeconds[utcDay] = existing + wholeSeconds;
                    tracker.TotalActiveSeconds += wholeSeconds;
                }
            }

            cursor = segmentEnd;
        }

        if (clampedEnd > tracker.EndedAtUtc)
        {
            tracker.EndedAtUtc = clampedEnd;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_subscribed)
        {
            _sessionManager.PlaybackStart -= OnPlaybackStart;
            _sessionManager.PlaybackProgress -= OnPlaybackProgress;
            _sessionManager.PlaybackStopped -= OnPlaybackStopped;
            _sessionManager.SessionEnded -= OnSessionEnded;
            _subscribed = false;
        }

        _sweepTimer?.Dispose();
        _gate.Dispose();
    }

    private void OnPlaybackStart(object? sender, PlaybackProgressEventArgs e)
    {
        _ = RunSafelyAsync(() => HandlePlaybackStartAsync(e, CancellationToken.None));
    }

    private void OnPlaybackProgress(object? sender, PlaybackProgressEventArgs e)
    {
        _ = RunSafelyAsync(() => HandlePlaybackProgressAsync(e, CancellationToken.None));
    }

    private void OnPlaybackStopped(object? sender, PlaybackStopEventArgs e)
    {
        _ = RunSafelyAsync(() => HandlePlaybackStoppedAsync(e, CancellationToken.None));
    }

    private void OnSessionEnded(object? sender, SessionEventArgs e)
    {
        _ = RunSafelyAsync(() => HandleSessionEndedAsync(e, CancellationToken.None));
    }

    private async Task RunSafelyAsync(Func<Task> action)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await action().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ignore normal shutdown cancellations.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error inside SchildiWatchtime playback tracker.");
        }
    }

    private async Task FlushAllOnShutdownAsync(CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var nowUtc = _timeProvider.GetUtcNow();
        var maxGapSeconds = config.GetEffectiveMaxProgressGapSeconds();
        var minSeconds = config.GetEffectiveMinPlaybackSeconds();

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var tracker in _activeTrackers.Values)
            {
                if (!tracker.IsPaused && nowUtc > tracker.LastTickUtc)
                {
                    AccumulateInterval(tracker, tracker.LastTickUtc, nowUtc, maxGapSeconds);
                }

                tracker.EndedAtUtc = nowUtc;
                await FlushTrackerLockedAsync(tracker, isFinal: true, minSeconds, cancellationToken).ConfigureAwait(false);
            }

            _activeTrackers.Clear();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task FinalizeOtherTrackersForSessionUserLockedAsync(
        string sessionKey,
        Guid userId,
        Guid newItemId,
        string newPlaySessionId,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var maxGapSeconds = config.GetEffectiveMaxProgressGapSeconds();
        var minSeconds = config.GetEffectiveMinPlaybackSeconds();

        var previousKeys = _activeTrackers.Keys
            .Where(k =>
                string.Equals(k.SessionKey, sessionKey, StringComparison.Ordinal)
                && k.UserId == userId
                && (k.ItemId != newItemId || !string.Equals(k.PlaySessionId, newPlaySessionId, StringComparison.Ordinal)))
            .ToList();

        foreach (var prevKey in previousKeys)
        {
            if (!_activeTrackers.Remove(prevKey, out var prevTracker))
            {
                continue;
            }

            if (!prevTracker.IsPaused && nowUtc > prevTracker.LastTickUtc)
            {
                AccumulateInterval(prevTracker, prevTracker.LastTickUtc, nowUtc, maxGapSeconds);
            }

            prevTracker.EndedAtUtc = nowUtc;
            await FlushTrackerLockedAsync(prevTracker, isFinal: true, minSeconds, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task FlushTrackerLockedAsync(
        ActivePlaybackTracker tracker,
        bool isFinal,
        int minSeconds,
        CancellationToken cancellationToken)
    {
        if (tracker.TotalActiveSeconds < minSeconds)
        {
            if (isFinal)
            {
                tracker.PendingDailySeconds.Clear();
            }

            return;
        }

        var deltas = new List<DailyWatchtimeDelta>();
        var startDate = DateOnly.FromDateTime(tracker.StartedAtUtc.UtcDateTime);
        var needSessionIncrement = !tracker.HasFlushedSessionCount;

        foreach (var (utcDay, seconds) in tracker.PendingDailySeconds)
        {
            if (seconds <= 0)
            {
                continue;
            }

            var sessionInc = needSessionIncrement && utcDay == startDate ? 1 : 0;
            if (sessionInc > 0)
            {
                needSessionIncrement = false;
            }

            deltas.Add(new DailyWatchtimeDelta(
                tracker.UserId,
                utcDay,
                tracker.ItemType,
                seconds,
                sessionInc));
        }

        if (needSessionIncrement)
        {
            deltas.Add(new DailyWatchtimeDelta(
                tracker.UserId,
                startDate,
                tracker.ItemType,
                0,
                1));
        }

        if (deltas.Count > 0)
        {
            await _store.AddDailyDeltasAsync(deltas, cancellationToken).ConfigureAwait(false);
            tracker.PendingDailySeconds.Clear();
            tracker.HasFlushedSessionCount = true;
        }

        if (tracker.TotalActiveSeconds > 0 && (deltas.Count > 0 || isFinal))
        {
            var record = new WatchtimeSessionRecord
            {
                Id = tracker.SessionRecordId,
                UserId = tracker.UserId,
                ItemId = tracker.ItemId,
                ItemName = tracker.ItemName,
                ItemType = tracker.ItemType,
                SeriesId = tracker.SeriesId,
                SeriesName = tracker.SeriesName,
                AlbumId = tracker.AlbumId,
                AlbumName = tracker.AlbumName,
                StartedAtUtc = tracker.StartedAtUtc,
                EndedAtUtc = tracker.EndedAtUtc >= tracker.StartedAtUtc ? tracker.EndedAtUtc : tracker.StartedAtUtc,
                ActiveSeconds = tracker.TotalActiveSeconds,
                ClientName = tracker.ClientName,
                DeviceName = tracker.DeviceName,
                PlayMethod = tracker.PlayMethod,
                Completed = tracker.Completed,
                Source = WatchtimeSources.Live
            };

            await _store.UpsertSessionAsync(record, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<List<User>> ResolveEligibleUsersAsync(
        PlaybackProgressEventArgs e,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var rawUsers = e.Users;
        if (rawUsers is null || rawUsers.Count == 0)
        {
            return [];
        }

        IEnumerable<User> candidates = rawUsers;
        if (!config.TrackAdditionalUsers)
        {
            var primaryUserId = e.Session?.UserId ?? Guid.Empty;
            var primary = primaryUserId != Guid.Empty
                ? rawUsers.FirstOrDefault(u => u.Id == primaryUserId)
                : rawUsers.FirstOrDefault();
            candidates = primary is not null ? [primary] : [];
        }

        var result = new List<User>();
        var seen = new HashSet<Guid>();

        foreach (var user in candidates)
        {
            if (user is null || user.Id == Guid.Empty || !seen.Add(user.Id))
            {
                continue;
            }

            if (user.HasPermission(PermissionKind.IsDisabled))
            {
                continue;
            }

            if (config.ExcludeHiddenUsers && user.HasPermission(PermissionKind.IsHidden))
            {
                continue;
            }

            if (config.AllowUserPrivacyOverrides)
            {
                var pref = await _preferencesStore.GetAsync(user.Id, cancellationToken).ConfigureAwait(false);
                if (pref?.TrackingEnabled == false)
                {
                    continue;
                }
            }

            result.Add(user);
        }

        return result;
    }

    private static HashSet<Guid> ExtractUserIds(PlaybackProgressEventArgs e)
    {
        var set = new HashSet<Guid>();
        if (e.Users is not null)
        {
            foreach (var u in e.Users)
            {
                if (u is not null && u.Id != Guid.Empty)
                {
                    set.Add(u.Id);
                }
            }
        }

        if (e.Session is not null && e.Session.UserId != Guid.Empty)
        {
            set.Add(e.Session.UserId);
        }

        return set;
    }

    private static string ResolveSessionKey(PlaybackProgressEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Session?.Id))
        {
            return e.Session.Id;
        }

        if (!string.IsNullOrEmpty(e.DeviceId))
        {
            return e.DeviceId;
        }

        return "unknown";
    }

    private static ActivePlaybackTracker CreateTracker(
        Guid userId,
        PlaybackProgressEventArgs e,
        string itemType,
        DateTimeOffset nowUtc)
    {
        var item = e.Item!;
        Guid? seriesId = null;
        string? seriesName = null;
        Guid? albumId = null;
        string? albumName = null;

        if (item is Episode episode)
        {
            seriesId = episode.SeriesId != Guid.Empty ? episode.SeriesId : null;
            seriesName = episode.SeriesName;
        }
        else if (item is Audio audio)
        {
            albumId = audio.ParentId != Guid.Empty ? audio.ParentId : null;
            albumName = audio.Album;
        }

        var tracker = new ActivePlaybackTracker
        {
            SessionRecordId = Guid.NewGuid(),
            UserId = userId,
            ItemId = item.Id,
            ItemName = item.Name ?? string.Empty,
            ItemType = itemType,
            SeriesId = seriesId,
            SeriesName = seriesName,
            AlbumId = albumId,
            AlbumName = albumName,
            StartedAtUtc = nowUtc,
            EndedAtUtc = nowUtc,
            LastTickUtc = nowUtc,
            LastCheckInUtc = nowUtc,
            IsPaused = e.IsPaused
        };

        UpdateMetadata(tracker, e);
        return tracker;
    }

    private static void UpdateMetadata(ActivePlaybackTracker tracker, PlaybackProgressEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(e.ClientName))
        {
            tracker.ClientName = e.ClientName;
        }
        else if (!string.IsNullOrWhiteSpace(e.Session?.Client))
        {
            tracker.ClientName = e.Session.Client;
        }

        if (!string.IsNullOrWhiteSpace(e.DeviceName))
        {
            tracker.DeviceName = e.DeviceName;
        }
        else if (!string.IsNullOrWhiteSpace(e.Session?.DeviceName))
        {
            tracker.DeviceName = e.Session.DeviceName;
        }

        var playMethod = e.Session?.PlayState?.PlayMethod;
        if (playMethod.HasValue)
        {
            tracker.PlayMethod = playMethod.Value.ToString();
        }
    }

    internal readonly record struct TrackerKey(
        string SessionKey,
        Guid UserId,
        Guid ItemId,
        string PlaySessionId);

    internal sealed class ActivePlaybackTracker
    {
        public Guid SessionRecordId { get; init; }

        public Guid UserId { get; init; }

        public Guid ItemId { get; init; }

        public string ItemName { get; init; } = string.Empty;

        public string ItemType { get; init; } = string.Empty;

        public Guid? SeriesId { get; init; }

        public string? SeriesName { get; init; }

        public Guid? AlbumId { get; init; }

        public string? AlbumName { get; init; }

        public DateTimeOffset StartedAtUtc { get; init; }

        public DateTimeOffset EndedAtUtc { get; set; }

        public DateTimeOffset LastTickUtc { get; set; }

        public DateTimeOffset LastCheckInUtc { get; set; }

        public bool IsPaused { get; set; }

        public bool Completed { get; set; }

        public bool HasFlushedSessionCount { get; set; }

        public double FractionalSeconds { get; set; }

        public int TotalActiveSeconds { get; set; }

        public string? ClientName { get; set; }

        public string? DeviceName { get; set; }

        public string? PlayMethod { get; set; }

        public Dictionary<DateOnly, int> PendingDailySeconds { get; } = new();

        public int GetPendingTotalSeconds() => PendingDailySeconds.Values.Sum();
    }
}
