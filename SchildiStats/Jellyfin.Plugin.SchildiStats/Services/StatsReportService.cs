using System.Globalization;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Provides screen-time reports, top items, playback history, reading sessions, and privacy preferences.</summary>
public interface IStatsReportService
{
    /// <summary>Gets capabilities and module flags.</summary>
    StatsPluginInfoDto GetPluginInfo(User? currentUser);

    /// <summary>Gets daily breakdown report for caller (or target user for admins).</summary>
    Task<StatsOperationResult<StatsReportDto>> GetReportAsync(User caller, Guid? targetUserId, int days, CancellationToken ct);

    /// <summary>Gets top watched/read titles in the given window.</summary>
    Task<StatsOperationResult<IReadOnlyList<TopItemDto>>> GetTopItemsAsync(User caller, Guid? targetUserId, int days, int limit, CancellationToken ct);

    /// <summary>Gets the most watched movies and series across all users in the given window, ranked by playback time.</summary>
    Task<IReadOnlyList<TopItemDto>> GetTrendingAsync(User caller, int days, int limit, CancellationToken ct);

    /// <summary>Gets detailed recent sessions.</summary>
    Task<StatsOperationResult<IReadOnlyList<StatsHistoryEntryDto>>> GetHistoryAsync(User caller, Guid? targetUserId, int days, int limit, CancellationToken ct);

    /// <summary>Records an active e-book reading session from SchildiBooks.</summary>
    Task<StatsOperationResult<StatsHistoryEntryDto>> RecordReadingSessionAsync(User user, ReadingSessionRequest request, CancellationToken ct);

    /// <summary>Gets effective privacy preferences for the caller.</summary>
    Task<StatsPreferencesDto> GetPreferencesAsync(User user, CancellationToken ct);

    /// <summary>Updates caller's privacy overrides.</summary>
    Task<StatsOperationResult<StatsPreferencesDto>> UpdatePreferencesAsync(User user, UpdateStatsPreferencesRequest request, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IStatsReportService"/>.</summary>
public sealed class StatsReportService : IStatsReportService
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IStatsStore _store;
    private readonly IStatsConfigurationProvider _config;
    private readonly ILiveWatchtimeProvider _live;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="StatsReportService"/>.</summary>
    public StatsReportService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IStatsStore store,
        IStatsConfigurationProvider config,
        ILiveWatchtimeProvider live)
        : this(userManager, libraryManager, store, config, live, TimeProvider.System)
    {
    }

    internal StatsReportService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IStatsStore store,
        IStatsConfigurationProvider config,
        ILiveWatchtimeProvider live,
        TimeProvider time)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _store = store;
        _config = config;
        _live = live;
        _time = time;
    }

    /// <inheritdoc />
    public StatsPluginInfoDto GetPluginInfo(User? currentUser)
    {
        var cfg = _config.Current;
        return new StatsPluginInfoDto
        {
            PluginName = "SchildiStats",
            Version = _config.PluginVersion,
            TrackingEnabled = cfg.EnableTracking,
            ReadingTimeEnabled = cfg.EnableReadingTime,
            WrappedEnabled = cfg.EnableWrapped,
            LeaderboardEnabled = cfg.EnableLeaderboard,
            QuotasEnabled = cfg.EnableQuotas,
            AllowUserPrivacyOverrides = cfg.AllowUserPrivacyOverrides,
            MaxRangeDays = cfg.GetEffectiveMaxRangeDays(),
            TrackAdditionalUsers = cfg.TrackAdditionalUsers,
            IsAdmin = currentUser is not null && StatsCategoryHelper.IsAdmin(currentUser)
        };
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<StatsReportDto>> GetReportAsync(User caller, Guid? targetUserId, int days, CancellationToken ct)
    {
        var targetRes = ResolveTargetUser(caller, targetUserId);
        if (targetRes.Status != StatsOperationStatus.Ok) return StatsOperationResult<StatsReportDto>.Forbidden(targetRes.Error!);
        var target = targetRes.Value!;

        var span = Math.Clamp(days, 1, _config.Current.GetEffectiveMaxRangeDays());
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var from = today.AddDays(-(span - 1));

        var buckets = await _store.GetDailyBucketsAsync(target.Id, from, today, ct).ConfigureAwait(false);
        var dailyMap = Enumerable.Range(0, span)
            .Select(i => from.AddDays(i))
            .ToDictionary(d => d, d => new StatsDailyDto { Date = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });

        var breakdown = new StatsBreakdownDto();
        var sessions = 0;

        foreach (var b in buckets)
        {
            if (!DateOnly.TryParseExact(b.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
            if (!dailyMap.TryGetValue(day, out var row)) continue;
            StatsCategoryHelper.AddToDaily(row, b.ItemType, b.TotalSeconds);
            StatsCategoryHelper.AddToBreakdown(breakdown, b.ItemType, b.TotalSeconds);
            sessions += b.SessionCount;
        }

        foreach (var delta in _live.GetUnflushedDeltas(target.Id))
        {
            if (!dailyMap.TryGetValue(delta.UtcDate, out var row)) continue;
            StatsCategoryHelper.AddToDaily(row, delta.ItemType, delta.AddedSeconds);
            StatsCategoryHelper.AddToBreakdown(breakdown, delta.ItemType, delta.AddedSeconds);
            sessions += delta.AddedSessionCount;
        }

        var daily = dailyMap.OrderBy(k => k.Key).Select(k => k.Value).ToList();
        var total = daily.Sum(d => d.TotalSeconds);
        var activeDates = dailyMap.Where(k => k.Value.TotalSeconds > 0).Select(k => k.Key).ToList();
        var (currentStreak, _) = StatsCategoryHelper.ComputeStreaks(activeDates, today);

        return StatsOperationResult<StatsReportDto>.Ok(new StatsReportDto
        {
            UserId = target.Id,
            UserName = target.Username,
            FromDate = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ToDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Days = span,
            TotalSeconds = total,
            AverageSecondsPerDay = total / span,
            ActiveDays = activeDates.Count,
            SessionCount = sessions,
            CurrentStreakDays = currentStreak,
            Breakdown = breakdown,
            Daily = daily
        });
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<IReadOnlyList<TopItemDto>>> GetTopItemsAsync(User caller, Guid? targetUserId, int days, int limit, CancellationToken ct)
    {
        var targetRes = ResolveTargetUser(caller, targetUserId);
        if (targetRes.Status != StatsOperationStatus.Ok) return StatsOperationResult<IReadOnlyList<TopItemDto>>.Forbidden(targetRes.Error!);
        var target = targetRes.Value!;

        var span = Math.Clamp(days, 1, _config.Current.GetEffectiveMaxRangeDays());
        var now = _time.GetUtcNow();
        var sessions = await _store.GetSessionsAsync(target.Id, now.AddDays(-span), now, ct).ConfigureAwait(false);
        var top = TakePerType(RankTitles(sessions), limit).ToList();
        return StatsOperationResult<IReadOnlyList<TopItemDto>>.Ok(top);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TopItemDto>> GetTrendingAsync(User caller, int days, int limit, CancellationToken ct)
    {
        var span = Math.Clamp(days, 1, _config.Current.GetEffectiveMaxRangeDays());
        var now = _time.GetUtcNow();
        // All users, but only as anonymous totals per title. Users who turned
        // tracking off have no sessions, so they are not counted.
        var sessions = await _store.GetSessionsAsync(null, now.AddDays(-span), now, ct).ConfigureAwait(false);
        var visible = RankTitles(sessions.Where(s => s.ItemType == "Movie" || (s.ItemType == "Episode" && s.SeriesId.HasValue)))
            // Only titles the caller may see (library access, parental rating).
            .Where(t => _libraryManager.GetItemById<BaseItem>(t.ItemId, caller) is not null);
        return TakePerType(visible, limit).ToList();
    }

    /// <summary>Totals per title (episodes count toward their series), ranked by <see cref="StatsCategoryHelper.RankByPlays"/>.</summary>
    private IEnumerable<TopItemDto> RankTitles(IEnumerable<StatsSessionRecord> sessions) =>
        sessions
            .GroupBy(s => s.SeriesId ?? s.ItemId)
            .Select(g =>
            {
                var sample = g.First();
                var type = sample.SeriesId.HasValue ? "Series" : sample.ItemType;
                return new TopItemDto
                {
                    ItemId = g.Key,
                    Name = sample.SeriesName ?? sample.ItemName,
                    ItemType = type,
                    SeriesName = sample.SeriesName,
                    SeriesId = sample.SeriesId,
                    TotalSeconds = g.Sum(x => x.ActiveSeconds),
                    SessionCount = g.Count(),
                    Plays = StatsCategoryHelper.Plays(type, g, id => _libraryManager.GetItemById(id)?.RunTimeTicks)
                };
            })
            .RankByPlays();

    /// <summary>The limit applies per type: episode counts would otherwise push every movie out of the list.</summary>
    private static IEnumerable<TopItemDto> TakePerType(IEnumerable<TopItemDto> ranked, int limit) =>
        ranked.GroupBy(t => t.ItemType).SelectMany(g => g.Take(Math.Clamp(limit, 1, 50)));

    /// <inheritdoc />
    public async Task<StatsOperationResult<IReadOnlyList<StatsHistoryEntryDto>>> GetHistoryAsync(User caller, Guid? targetUserId, int days, int limit, CancellationToken ct)
    {
        var targetRes = ResolveTargetUser(caller, targetUserId);
        if (targetRes.Status != StatsOperationStatus.Ok) return StatsOperationResult<IReadOnlyList<StatsHistoryEntryDto>>.Forbidden(targetRes.Error!);
        var target = targetRes.Value!;

        var span = Math.Clamp(days, 1, _config.Current.GetEffectiveMaxRangeDays());
        var now = _time.GetUtcNow();
        var sessions = await _store.GetSessionsAsync(target.Id, now.AddDays(-span), now, ct).ConfigureAwait(false);

        var entries = sessions.Take(Math.Clamp(limit, 1, 100))
            .Select(s => new StatsHistoryEntryDto
            {
                Id = s.Id,
                ItemId = s.ItemId,
                ItemName = s.ItemName,
                ItemType = s.ItemType,
                SeriesName = s.SeriesName,
                ActiveSeconds = s.ActiveSeconds,
                StartedAtUtc = s.StartedAtUtc,
                EndedAtUtc = s.EndedAtUtc,
                ClientName = s.ClientName
            }).ToList();

        return StatsOperationResult<IReadOnlyList<StatsHistoryEntryDto>>.Ok(entries);
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<StatsHistoryEntryDto>> RecordReadingSessionAsync(User user, ReadingSessionRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableReadingTime) return StatsOperationResult<StatsHistoryEntryDto>.Forbidden("Reading time tracking is disabled.");

        var prefs = await GetPreferencesAsync(user, ct).ConfigureAwait(false);
        if (!prefs.TrackingEnabled) return StatsOperationResult<StatsHistoryEntryDto>.Forbidden("Tracking is disabled for this user.");

        var item = _libraryManager.GetItemById<BaseItem>(request.ItemId, user);
        if (item is null) return StatsOperationResult<StatsHistoryEntryDto>.NotFound("Book item not found.");

        var minSec = cfg.GetEffectiveMinPlaybackSeconds();
        if (request.DurationSeconds < minSec || request.DurationSeconds > 14400)
        {
            return StatsOperationResult<StatsHistoryEntryDto>.BadRequest($"DurationSeconds must be between {minSec} and 14400.");
        }

        var end = request.EndedAtUtc?.ToUniversalTime() ?? _time.GetUtcNow();
        var start = end.AddSeconds(-request.DurationSeconds);
        var record = new StatsSessionRecord
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            ItemId = item.Id,
            ItemName = item.Name ?? string.Empty,
            ItemType = "Book",
            Genres = item.Genres?.ToList() ?? [],
            ActiveSeconds = request.DurationSeconds,
            StartedAtUtc = start,
            EndedAtUtc = end,
            ClientName = string.IsNullOrWhiteSpace(request.ClientName) ? "SchildiBooks" : request.ClientName.Trim()
        };

        await _store.AddSessionAsync(record, alsoAddDailyDelta: true, ct).ConfigureAwait(false);
        return StatsOperationResult<StatsHistoryEntryDto>.Ok(new StatsHistoryEntryDto
        {
            Id = record.Id,
            ItemId = record.ItemId,
            ItemName = record.ItemName,
            ItemType = record.ItemType,
            ActiveSeconds = record.ActiveSeconds,
            StartedAtUtc = record.StartedAtUtc,
            EndedAtUtc = record.EndedAtUtc,
            ClientName = record.ClientName
        });
    }

    /// <inheritdoc />
    public async Task<StatsPreferencesDto> GetPreferencesAsync(User user, CancellationToken ct)
    {
        var cfg = _config.Current;
        var all = await _store.GetAllPreferencesAsync(ct).ConfigureAwait(false);
        all.TryGetValue(user.Id, out var saved);
        var canOverride = cfg.AllowUserPrivacyOverrides;
        return new StatsPreferencesDto
        {
            TrackingEnabled = canOverride && saved?.TrackingEnabled is bool te ? te : cfg.EnableTracking,
            ShowOnLeaderboard = canOverride && saved?.ShowOnLeaderboard is bool lb && lb,
            CanOverride = canOverride,
            UsingServerDefaults = saved is null || (saved.TrackingEnabled is null && saved.ShowOnLeaderboard is null)
        };
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<StatsPreferencesDto>> UpdatePreferencesAsync(User user, UpdateStatsPreferencesRequest request, CancellationToken ct)
    {
        if (!_config.Current.AllowUserPrivacyOverrides)
            return StatsOperationResult<StatsPreferencesDto>.Forbidden("User privacy overrides are disabled.");

        await _store.SavePreferencesAsync(new UserStatsPreferencesRecord
        {
            UserId = user.Id,
            TrackingEnabled = request.TrackingEnabled,
            ShowOnLeaderboard = request.ShowOnLeaderboard
        }, ct).ConfigureAwait(false);

        return StatsOperationResult<StatsPreferencesDto>.Ok(await GetPreferencesAsync(user, ct).ConfigureAwait(false));
    }

    private StatsOperationResult<User> ResolveTargetUser(User caller, Guid? targetUserId)
    {
        if (!targetUserId.HasValue || targetUserId.Value == Guid.Empty || targetUserId.Value == caller.Id)
            return StatsOperationResult<User>.Ok(caller);
        if (!StatsCategoryHelper.IsAdmin(caller))
            return StatsOperationResult<User>.Forbidden("Only administrators can view other users' statistics.");
        var user = _userManager.GetUserById(targetUserId.Value);
        return user is not null
            ? StatsOperationResult<User>.Ok(user)
            : StatsOperationResult<User>.NotFound("Target user not found.");
    }
}
