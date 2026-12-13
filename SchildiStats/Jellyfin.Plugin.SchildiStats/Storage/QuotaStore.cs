namespace Jellyfin.Plugin.SchildiStats.Storage;

/// <summary>Persistence for optional per-user daily time quotas and admin bonus grants.</summary>
public interface IQuotaStore
{
    /// <summary>Gets a user's quota record, or null when unlimited.</summary>
    Task<UserQuotaRecord?> GetAsync(Guid userId, CancellationToken ct);

    /// <summary>Gets all configured quotas.</summary>
    Task<IReadOnlyList<UserQuotaRecord>> GetAllAsync(CancellationToken ct);

    /// <summary>Sets or clears a user's daily minute limit.</summary>
    Task<UserQuotaRecord> SetLimitAsync(Guid userId, int dailyLimitMinutes, CancellationToken ct);

    /// <summary>Adds bonus minutes for the specified UTC date.</summary>
    Task<UserQuotaRecord> AddBonusAsync(Guid userId, DateOnly utcDate, int bonusMinutes, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IQuotaStore"/>.</summary>
public sealed class JsonQuotaStore : IQuotaStore, IDisposable
{
    private readonly AtomicJsonFile<QuotaFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonQuotaStore"/>.</summary>
    public JsonQuotaStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<QuotaFileState>(pathProvider, "quotas.json");
    }

    /// <inheritdoc />
    public Task<UserQuotaRecord?> GetAsync(Guid userId, CancellationToken ct) =>
        _file.ReadAsync(s => s.Quotas.FirstOrDefault(q => q.UserId == userId), ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<UserQuotaRecord>> GetAllAsync(CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<UserQuotaRecord>>(s => s.Quotas.ToList(), ct);

    /// <inheritdoc />
    public Task<UserQuotaRecord> SetLimitAsync(Guid userId, int dailyLimitMinutes, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var clamped = Math.Clamp(dailyLimitMinutes, 0, 1440);
            var existing = s.Quotas.FirstOrDefault(q => q.UserId == userId);
            if (clamped == 0)
            {
                if (existing is not null) s.Quotas.Remove(existing);
                return (new UserQuotaRecord { UserId = userId, DailyLimitMinutes = 0 }, existing is not null);
            }

            if (existing is null)
            {
                existing = new UserQuotaRecord { UserId = userId, DailyLimitMinutes = clamped };
                s.Quotas.Add(existing);
            }
            else
            {
                existing.DailyLimitMinutes = clamped;
            }

            return (existing, true);
        }, ct);

    /// <inheritdoc />
    public Task<UserQuotaRecord> AddBonusAsync(Guid userId, DateOnly utcDate, int bonusMinutes, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var dateKey = utcDate.ToString("yyyy-MM-dd");
            var existing = s.Quotas.FirstOrDefault(q => q.UserId == userId);
            if (existing is null)
            {
                existing = new UserQuotaRecord { UserId = userId, DailyLimitMinutes = 0 };
                s.Quotas.Add(existing);
            }

            if (existing.BonusDate != dateKey)
            {
                existing.BonusDate = dateKey;
                existing.BonusMinutes = 0;
            }

            existing.BonusMinutes += Math.Clamp(bonusMinutes, 1, 240);
            return (existing, true);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class QuotaFileState
    {
        public List<UserQuotaRecord> Quotas { get; set; } = [];
    }
}
