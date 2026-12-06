using Jellyfin.Plugin.SchildiWatchtime.Services;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiWatchtime.Tasks;

/// <summary>
/// Native Jellyfin scheduled task that prunes detailed session records older than the configured retention period
/// while preserving aggregated daily totals permanently.
/// </summary>
public sealed class WatchtimeMaintenanceTask : IScheduledTask
{
    private readonly IWatchtimeStore _store;
    private readonly IWatchtimeConfigurationProvider _configProvider;
    private readonly ILogger<WatchtimeMaintenanceTask> _logger;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="WatchtimeMaintenanceTask"/> class.
    /// </summary>
    public WatchtimeMaintenanceTask(
        IWatchtimeStore store,
        IWatchtimeConfigurationProvider configProvider,
        ILogger<WatchtimeMaintenanceTask> logger)
        : this(store, configProvider, logger, TimeProvider.System)
    {
    }

    internal WatchtimeMaintenanceTask(
        IWatchtimeStore store,
        IWatchtimeConfigurationProvider configProvider,
        ILogger<WatchtimeMaintenanceTask> logger,
        TimeProvider timeProvider)
    {
        _store = store;
        _configProvider = configProvider;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public string Name => "SchildiWatchtime-Sitzungen bereinigen";

    /// <inheritdoc />
    public string Key => "SchildiWatchtimeMaintenance";

    /// <inheritdoc />
    public string Description =>
        "Entfernt detaillierte Wiedergabesitzungen, die älter als die konfigurierte Aufbewahrungsdauer sind. Aggregierte Tageswerte bleiben erhalten.";

    /// <inheritdoc />
    public string Category => "SchildiWatchtime";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        progress.Report(0);

        var retentionDays = _configProvider.Current.GetEffectiveSessionRetentionDays();
        if (retentionDays <= 0)
        {
            _logger.LogInformation("SchildiWatchtime session retention is unlimited; skipping cleanup.");
            progress.Report(100);
            return;
        }

        var cutoffUtc = _timeProvider.GetUtcNow().AddDays(-retentionDays);
        var removed = await _store.PruneSessionsOlderThanAsync(cutoffUtc, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "SchildiWatchtime maintenance pruned {RemovedCount} session records older than {CutoffUtc:O}.",
            removed,
            cutoffUtc);

        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.DailyTrigger,
                TimeOfDayTicks = TimeSpan.FromHours(4).Ticks
            }
        ];
    }
}
