using System.Globalization;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Manages optional daily per-user time quotas and admin "+15 min" bonus grants.</summary>
public interface IQuotaService
{
    /// <summary>Gets today's quota status for caller (or target user for admins).</summary>
    Task<StatsOperationResult<QuotaStatusDto>> GetQuotaAsync(User caller, Guid? targetUserId, CancellationToken ct);

    /// <summary>Lists all configured user quotas (admin only).</summary>
    Task<StatsOperationResult<IReadOnlyList<QuotaStatusDto>>> GetAllQuotasAsync(User admin, CancellationToken ct);

    /// <summary>Sets or clears a user's daily minute limit (admin only).</summary>
    Task<StatsOperationResult<QuotaStatusDto>> SetQuotaAsync(User admin, Guid targetUserId, int dailyLimitMinutes, CancellationToken ct);

    /// <summary>Grants additional bonus minutes for today and optionally notifies active sessions (admin only).</summary>
    Task<StatsOperationResult<QuotaStatusDto>> GrantBonusAsync(User admin, Guid targetUserId, int bonusMinutes, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IQuotaService"/>.</summary>
public sealed class QuotaService : IQuotaService
{
    private readonly IUserManager _userManager;
    private readonly IQuotaStore _quotas;
    private readonly IStatsStore _stats;
    private readonly ILiveWatchtimeProvider _live;
    private readonly ISessionManager _sessions;
    private readonly IStatsConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="QuotaService"/>.</summary>
    public QuotaService(
        IUserManager userManager,
        IQuotaStore quotas,
        IStatsStore stats,
        ILiveWatchtimeProvider live,
        ISessionManager sessions,
        IStatsConfigurationProvider config)
        : this(userManager, quotas, stats, live, sessions, config, TimeProvider.System)
    {
    }

    internal QuotaService(
        IUserManager userManager,
        IQuotaStore quotas,
        IStatsStore stats,
        ILiveWatchtimeProvider live,
        ISessionManager sessions,
        IStatsConfigurationProvider config,
        TimeProvider time)
    {
        _userManager = userManager;
        _quotas = quotas;
        _stats = stats;
        _live = live;
        _sessions = sessions;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<QuotaStatusDto>> GetQuotaAsync(User caller, Guid? targetUserId, CancellationToken ct)
    {
        if (!_config.Current.EnableQuotas) return StatsOperationResult<QuotaStatusDto>.Forbidden("Quotas are disabled.");
        var target = caller;
        if (targetUserId.HasValue && targetUserId.Value != Guid.Empty && targetUserId.Value != caller.Id)
        {
            if (!StatsCategoryHelper.IsAdmin(caller)) return StatsOperationResult<QuotaStatusDto>.Forbidden("Admin permission required.");
            target = _userManager.GetUserById(targetUserId.Value);
            if (target is null) return StatsOperationResult<QuotaStatusDto>.NotFound("User not found.");
        }

        var record = await _quotas.GetAsync(target.Id, ct).ConfigureAwait(false);
        return StatsOperationResult<QuotaStatusDto>.Ok(await BuildStatusAsync(target, record, ct).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<IReadOnlyList<QuotaStatusDto>>> GetAllQuotasAsync(User admin, CancellationToken ct)
    {
        if (!_config.Current.EnableQuotas) return StatsOperationResult<IReadOnlyList<QuotaStatusDto>>.Forbidden("Quotas are disabled.");
        if (!StatsCategoryHelper.IsAdmin(admin)) return StatsOperationResult<IReadOnlyList<QuotaStatusDto>>.Forbidden("Admin permission required.");

        var all = await _quotas.GetAllAsync(ct).ConfigureAwait(false);
        var list = new List<QuotaStatusDto>();
        foreach (var q in all)
        {
            var user = _userManager.GetUserById(q.UserId);
            if (user is not null) list.Add(await BuildStatusAsync(user, q, ct).ConfigureAwait(false));
        }

        return StatsOperationResult<IReadOnlyList<QuotaStatusDto>>.Ok(list);
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<QuotaStatusDto>> SetQuotaAsync(User admin, Guid targetUserId, int dailyLimitMinutes, CancellationToken ct)
    {
        if (!_config.Current.EnableQuotas) return StatsOperationResult<QuotaStatusDto>.Forbidden("Quotas are disabled.");
        if (!StatsCategoryHelper.IsAdmin(admin)) return StatsOperationResult<QuotaStatusDto>.Forbidden("Admin permission required.");
        var user = _userManager.GetUserById(targetUserId);
        if (user is null) return StatsOperationResult<QuotaStatusDto>.NotFound("User not found.");

        var updated = await _quotas.SetLimitAsync(targetUserId, dailyLimitMinutes, ct).ConfigureAwait(false);
        return StatsOperationResult<QuotaStatusDto>.Ok(await BuildStatusAsync(user, updated, ct).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<QuotaStatusDto>> GrantBonusAsync(User admin, Guid targetUserId, int bonusMinutes, CancellationToken ct)
    {
        if (!_config.Current.EnableQuotas) return StatsOperationResult<QuotaStatusDto>.Forbidden("Quotas are disabled.");
        if (!StatsCategoryHelper.IsAdmin(admin)) return StatsOperationResult<QuotaStatusDto>.Forbidden("Admin permission required.");
        var user = _userManager.GetUserById(targetUserId);
        if (user is null) return StatsOperationResult<QuotaStatusDto>.NotFound("User not found.");

        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var updated = await _quotas.AddBonusAsync(targetUserId, today, bonusMinutes, ct).ConfigureAwait(false);

        var activeSessions = _sessions.Sessions.Where(s => s is not null && s.IsActive && s.UserId == user.Id && !string.IsNullOrEmpty(s.Id)).ToList();
        if (activeSessions.Count > 0)
        {
            var cmd = new GeneralCommand
            {
                Name = GeneralCommandType.DisplayMessage,
                ControllingUserId = admin.Id
            };
            cmd.Arguments["Header"] = "Zusätzliche Bildschirmzeit";
            cmd.Arguments["Text"] = $"+{Math.Clamp(bonusMinutes, 1, 240)} Minuten wurden freigegeben!";
            cmd.Arguments["TimeoutMs"] = "6000";
            foreach (var s in activeSessions)
            {
                try { await _sessions.SendGeneralCommand(string.Empty, s.Id, cmd, ct).ConfigureAwait(false); }
                catch { }
            }
        }

        return StatsOperationResult<QuotaStatusDto>.Ok(await BuildStatusAsync(user, updated, ct).ConfigureAwait(false));
    }

    private async Task<QuotaStatusDto> BuildStatusAsync(User user, UserQuotaRecord? rec, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var todayKey = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var buckets = await _stats.GetDailyBucketsAsync(user.Id, today, today, ct).ConfigureAwait(false);
        var usedSeconds = buckets.Sum(b => b.TotalSeconds)
            + _live.GetUnflushedDeltas(user.Id).Where(d => d.UtcDate == today).Sum(d => d.AddedSeconds);
        var usedMinutes = (int)(usedSeconds / 60);

        var baseLimit = rec?.DailyLimitMinutes ?? 0;
        var bonus = rec is not null && rec.BonusDate == todayKey ? rec.BonusMinutes : 0;
        var hasQuota = baseLimit > 0;
        var effective = hasQuota ? baseLimit + bonus : 0;
        var remaining = hasQuota ? Math.Max(0, effective - usedMinutes) : 0;

        return new QuotaStatusDto
        {
            UserId = user.Id,
            UserName = user.Username,
            HasQuota = hasQuota,
            DailyLimitMinutes = baseLimit,
            TodayBonusMinutes = bonus,
            EffectiveLimitMinutes = effective,
            UsedMinutesToday = usedMinutes,
            RemainingMinutesToday = remaining,
            IsExceeded = hasQuota && usedMinutes >= effective
        };
    }
}
