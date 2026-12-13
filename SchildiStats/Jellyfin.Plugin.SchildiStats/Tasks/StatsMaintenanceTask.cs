using Jellyfin.Plugin.SchildiStats.Services;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.SchildiStats.Tasks;

/// <summary>Scheduled maintenance task pruning aged detailed playback sessions while preserving daily totals.</summary>
public sealed class StatsMaintenanceTask : IScheduledTask
{
    private readonly IStatsStore _store;
    private readonly IStatsConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="StatsMaintenanceTask"/>.</summary>
    public StatsMaintenanceTask(IStatsStore store, IStatsConfigurationProvider config)
        : this(store, config, TimeProvider.System)
    {
    }

    internal StatsMaintenanceTask(IStatsStore store, IStatsConfigurationProvider config, TimeProvider time)
    {
        _store = store;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public string Name => "SchildiStats Cleanup";

    /// <inheritdoc />
    public string Key => "SchildiStatsCleanup";

    /// <inheritdoc />
    public string Description => "Prunes detailed session history older than the configured retention period while preserving daily aggregates.";

    /// <inheritdoc />
    public string Category => "SchildiStats";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var cutoff = _time.GetUtcNow().AddDays(-_config.Current.GetEffectiveRetentionDays());
        await _store.PruneSessionsAsync(cutoff, cancellationToken).ConfigureAwait(false);
        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() =>
    [
        new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(3).Ticks
        }
    ];
}
