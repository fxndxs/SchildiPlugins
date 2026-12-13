using Jellyfin.Plugin.SchildiConnect.Services;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.SchildiConnect.Tasks;

/// <summary>Daily scheduled maintenance task pruning expired share links, announcements, votes, messages, and radar alerts.</summary>
public sealed class ConnectMaintenanceTask : IScheduledTask
{
    private readonly IMessageStore _messages;
    private readonly IVoteStore _votes;
    private readonly IDeskStore _desk;
    private readonly IRadarStore _radar;
    private readonly IConnectConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="ConnectMaintenanceTask"/>.</summary>
    public ConnectMaintenanceTask(
        IMessageStore messages,
        IVoteStore votes,
        IDeskStore desk,
        IRadarStore radar,
        IConnectConfigurationProvider config)
        : this(messages, votes, desk, radar, config, TimeProvider.System)
    {
    }

    internal ConnectMaintenanceTask(
        IMessageStore messages,
        IVoteStore votes,
        IDeskStore desk,
        IRadarStore radar,
        IConnectConfigurationProvider config,
        TimeProvider time)
    {
        _messages = messages;
        _votes = votes;
        _desk = desk;
        _radar = radar;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public string Name => "SchildiConnect Cleanup";

    /// <inheritdoc />
    public string Key => "SchildiConnectCleanup";

    /// <inheritdoc />
    public string Description => "Removes expired share links, expired announcements, and aged messages, votes, and release radar entries.";

    /// <inheritdoc />
    public string Category => "SchildiConnect";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var retention = TimeSpan.FromDays(_config.Current.GetEffectiveRetentionDays());

        await _messages.PruneAsync(now, retention, cancellationToken).ConfigureAwait(false);
        progress.Report(25);

        await _votes.PruneAsync(now, retention, cancellationToken).ConfigureAwait(false);
        progress.Report(50);

        await _desk.PruneAsync(now, cancellationToken).ConfigureAwait(false);
        progress.Report(75);

        await _radar.PruneAsync(now, retention, cancellationToken).ConfigureAwait(false);
        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() =>
    [
        new TaskTriggerInfo
        {
            Type = TaskTriggerInfoType.DailyTrigger,
            TimeOfDayTicks = TimeSpan.FromHours(4).Ticks
        }
    ];
}
