using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiWatchtime.Services;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiWatchtime.Tasks;

/// <summary>
/// Optional on-demand Jellyfin scheduled task that imports historical daily estimates from Jellyfin's native
/// <c>UserData</c> (<c>LastPlayedDate</c>, <c>RunTimeTicks</c>, <c>PlaybackPositionTicks</c>).
/// Stored separately as <c>NativeBackfill</c> so live-tracked days are never overwritten or double-counted.
/// </summary>
public sealed class NativeBackfillTask : IScheduledTask
{
    private const int MaxSecondsPerItem = 12 * 3600;

    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IWatchtimeStore _store;
    private readonly IWatchtimePreferencesStore _preferencesStore;
    private readonly IWatchtimeConfigurationProvider _configProvider;
    private readonly ILogger<NativeBackfillTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="NativeBackfillTask"/> class.
    /// </summary>
    public NativeBackfillTask(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        IWatchtimeStore store,
        IWatchtimePreferencesStore preferencesStore,
        IWatchtimeConfigurationProvider configProvider,
        ILogger<NativeBackfillTask> logger)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _store = store;
        _preferencesStore = preferencesStore;
        _configProvider = configProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Historische Wiedergabezeit aus Jellyfin-Daten importieren";

    /// <inheritdoc />
    public string Key => "SchildiWatchtimeNativeBackfill";

    /// <inheritdoc />
    public string Description =>
        "Optionaler Import historischer Tageswerte aus Jellyfins nativer UserData (LastPlayedDate + Laufzeit). Live erfasste Tage bleiben unberührt; mehrfaches Ausführen ist idempotent.";

    /// <inheritdoc />
    public string Category => "SchildiWatchtime";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        progress.Report(0);

        var config = _configProvider.Current;
        var excludedTypes = config.GetExcludedItemTypeSet();
        var allUsers = _userManager.GetUsers().ToList();
        var allPrefs = await _preferencesStore.GetAllAsync(cancellationToken).ConfigureAwait(false);

        var deltas = new List<DailyWatchtimeDelta>();
        var totalUsers = Math.Max(allUsers.Count, 1);

        for (var i = 0; i < allUsers.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var user = allUsers[i];

            if (user.HasPermission(PermissionKind.IsDisabled))
            {
                continue;
            }

            if (config.ExcludeHiddenUsers && user.HasPermission(PermissionKind.IsHidden))
            {
                continue;
            }

            if (config.AllowUserPrivacyOverrides
                && allPrefs.TryGetValue(user.Id, out var pref)
                && pref.TrackingEnabled == false)
            {
                continue;
            }

            var candidateById = new Dictionary<Guid, BaseItem>();

            var playedItems = _libraryManager.GetItemList(new InternalItemsQuery(user)
            {
                IsPlayed = true,
                Recursive = true
            }) ?? [];

            foreach (var item in playedItems)
            {
                candidateById[item.Id] = item;
            }

            var resumableItems = _libraryManager.GetItemList(new InternalItemsQuery(user)
            {
                IsResumable = true,
                Recursive = true
            }) ?? [];

            foreach (var item in resumableItems)
            {
                candidateById[item.Id] = item;
            }

            if (candidateById.Count > 0)
            {
                var items = candidateById.Values.ToList();
                var batchData = _userDataManager.GetUserDataBatch(items, user);

                foreach (var item in items)
                {
                    var itemType = item.GetBaseItemKind().ToString();
                    if (excludedTypes.Contains(itemType))
                    {
                        continue;
                    }

                    UserItemData? userData = null;
                    if (batchData is null || !batchData.TryGetValue(item.Id, out userData))
                    {
                        userData = _userDataManager.GetUserData(user, item);
                    }

                    if (userData?.LastPlayedDate is null)
                    {
                        continue;
                    }

                    var estimatedSeconds = EstimateLastPlaySeconds(item, userData);
                    if (estimatedSeconds <= 0)
                    {
                        continue;
                    }

                    var lastPlayedUtc = userData.LastPlayedDate.Value.Kind == DateTimeKind.Unspecified
                        ? DateTime.SpecifyKind(userData.LastPlayedDate.Value, DateTimeKind.Utc)
                        : userData.LastPlayedDate.Value.ToUniversalTime();

                    deltas.Add(new DailyWatchtimeDelta(
                        user.Id,
                        DateOnly.FromDateTime(lastPlayedUtc),
                        itemType,
                        estimatedSeconds,
                        1));
                }
            }

            progress.Report(Math.Min(90.0, ((i + 1) / (double)totalUsers) * 90.0));
        }

        var populated = await _store.ReplaceBackfillAsync(deltas, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "SchildiWatchtime native backfill completed: processed {ItemCount} historical item plays across {BucketCount} daily buckets.",
            deltas.Count,
            populated);

        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => [];

    internal static int EstimateLastPlaySeconds(BaseItem item, UserItemData userData)
    {
        var runtimeTicks = Math.Max(0L, item.RunTimeTicks ?? 0L);
        long estimatedTicks;

        if (userData.Played)
        {
            estimatedTicks = runtimeTicks;
        }
        else
        {
            var positionTicks = Math.Max(0L, userData.PlaybackPositionTicks);
            estimatedTicks = runtimeTicks > 0 ? Math.Min(positionTicks, runtimeTicks) : positionTicks;
        }

        if (estimatedTicks <= 0)
        {
            return 0;
        }

        var seconds = estimatedTicks / TimeSpan.TicksPerSecond;
        return (int)Math.Clamp(seconds, 0L, MaxSecondsPerItem);
    }
}
