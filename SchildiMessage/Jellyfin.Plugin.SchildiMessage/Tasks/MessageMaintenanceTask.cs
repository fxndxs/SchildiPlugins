using Jellyfin.Plugin.SchildiMessage.Services;
using Jellyfin.Plugin.SchildiMessage.Storage;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiMessage.Tasks;

/// <summary>
/// Native Jellyfin scheduled task that removes expired share links and direct messages
/// older than the configured retention period.
/// </summary>
public sealed class MessageMaintenanceTask : IScheduledTask
{
    private readonly IMessageStore _messageStore;
    private readonly IShareLinkStore _shareLinkStore;
    private readonly IMessageConfigurationProvider _configProvider;
    private readonly ILogger<MessageMaintenanceTask> _logger;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessageMaintenanceTask"/> class.
    /// </summary>
    public MessageMaintenanceTask(
        IMessageStore messageStore,
        IShareLinkStore shareLinkStore,
        IMessageConfigurationProvider configProvider,
        ILogger<MessageMaintenanceTask> logger)
        : this(messageStore, shareLinkStore, configProvider, logger, TimeProvider.System)
    {
    }

    internal MessageMaintenanceTask(
        IMessageStore messageStore,
        IShareLinkStore shareLinkStore,
        IMessageConfigurationProvider configProvider,
        ILogger<MessageMaintenanceTask> logger,
        TimeProvider timeProvider)
    {
        _messageStore = messageStore;
        _shareLinkStore = shareLinkStore;
        _configProvider = configProvider;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public string Name => "SchildiMessage bereinigen";

    /// <inheritdoc />
    public string Key => "SchildiMessageMaintenance";

    /// <inheritdoc />
    public string Description =>
        "Entfernt abgelaufene Share-Links sowie Direktempfehlungen, die älter als die konfigurierte Aufbewahrungsdauer sind.";

    /// <inheritdoc />
    public string Category => "SchildiMessage";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        progress.Report(0);

        var nowUtc = _timeProvider.GetUtcNow();
        var expiredShares = await _shareLinkStore.PruneExpiredAsync(nowUtc, cancellationToken).ConfigureAwait(false);
        progress.Report(50);

        var retentionDays = _configProvider.Current.GetEffectiveMessageRetentionDays();
        var prunedMessages = 0;
        if (retentionDays > 0)
        {
            var cutoffUtc = nowUtc.AddDays(-retentionDays);
            prunedMessages = await _messageStore.PruneOlderThanAsync(cutoffUtc, cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "SchildiMessage maintenance pruned {ExpiredShares} expired share links and {PrunedMessages} old messages.",
            expiredShares,
            prunedMessages);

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
