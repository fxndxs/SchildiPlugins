using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>Manages user release radar subscriptions (ID-first for Jellyfin 12.4/13) and bundled new-release alerts.</summary>
public interface IRadarService
{
    /// <summary>Gets all radar subscriptions for the calling user.</summary>
    Task<ConnectOperationResult<IReadOnlyList<RadarSubscriptionDto>>> GetSubscriptionsAsync(User user, CancellationToken ct);

    /// <summary>Creates a subscription to a Series, Person, Artist, Author, or Genre.</summary>
    Task<ConnectOperationResult<RadarSubscriptionDto>> CreateSubscriptionAsync(User user, CreateRadarSubscriptionRequest request, CancellationToken ct);

    /// <summary>Deletes a subscription owned by the user.</summary>
    Task<ConnectOperationResult<bool>> DeleteSubscriptionAsync(User user, Guid subscriptionId, CancellationToken ct);

    /// <summary>Gets the user's bundled release radar feed.</summary>
    Task<ConnectOperationResult<RadarFeedResponseDto>> GetFeedAsync(User user, bool unreadOnly, int limit, CancellationToken ct);

    /// <summary>Marks all unread radar events for the user as read.</summary>
    Task<ConnectOperationResult<int>> MarkAllReadAsync(User user, CancellationToken ct);

    /// <summary>Processes a newly added Jellyfin item against subscriptions and auto-tracked series.</summary>
    Task OnItemAddedAsync(BaseItem item, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IRadarService"/>.</summary>
public sealed class RadarService : IRadarService
{
    private static readonly HashSet<string> ValidKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "Series", "Person", "Artist", "Author", "Genre"
    };

    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IRadarStore _store;
    private readonly IMessageService _messageService;
    private readonly IConnectConfigurationProvider _config;
    private readonly ILiveNotificationDispatcher _notifications;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="RadarService"/>.</summary>
    public RadarService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IRadarStore store,
        IMessageService messageService,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications)
        : this(userManager, libraryManager, store, messageService, config, notifications, TimeProvider.System)
    {
    }

    internal RadarService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IRadarStore store,
        IMessageService messageService,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications,
        TimeProvider time)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _store = store;
        _messageService = messageService;
        _config = config;
        _notifications = notifications;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IReadOnlyList<RadarSubscriptionDto>>> GetSubscriptionsAsync(User user, CancellationToken ct)
    {
        if (!_config.Current.EnableReleaseRadar)
        {
            return ConnectOperationResult<IReadOnlyList<RadarSubscriptionDto>>.Forbidden("Release radar is disabled.");
        }

        var subs = await _store.GetSubscriptionsAsync(user.Id, ct).ConfigureAwait(false);
        return ConnectOperationResult<IReadOnlyList<RadarSubscriptionDto>>.Ok(subs.Select(MapSub).ToList());
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<RadarSubscriptionDto>> CreateSubscriptionAsync(User user, CreateRadarSubscriptionRequest request, CancellationToken ct)
    {
        if (!_config.Current.EnableReleaseRadar)
        {
            return ConnectOperationResult<RadarSubscriptionDto>.Forbidden("Release radar is disabled.");
        }

        if (string.IsNullOrWhiteSpace(request.Kind) || !ValidKinds.Contains(request.Kind))
        {
            return ConnectOperationResult<RadarSubscriptionDto>.BadRequest("Kind must be Series, Person, Artist, Author, or Genre.");
        }

        var kind = request.Kind.Trim();
        var isGenre = string.Equals(kind, "Genre", StringComparison.OrdinalIgnoreCase);

        if (!isGenre && (!request.TargetId.HasValue || request.TargetId.Value == Guid.Empty))
        {
            return ConnectOperationResult<RadarSubscriptionDto>.BadRequest("TargetId is required for entity subscriptions.");
        }

        var targetName = ConnectHelper.NormalizeOptionalText(request.TargetName, 160);
        if (!isGenre && request.TargetId.HasValue && string.IsNullOrEmpty(targetName))
        {
            var resolved = _libraryManager.GetItemById(request.TargetId.Value);
            targetName = resolved?.Name;
        }

        if (string.IsNullOrEmpty(targetName))
        {
            return ConnectOperationResult<RadarSubscriptionDto>.BadRequest("TargetName could not be resolved.");
        }

        var saved = await _store.UpsertSubscriptionAsync(new RadarSubscriptionRecord
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            Kind = kind,
            TargetId = isGenre ? null : request.TargetId,
            TargetName = targetName,
            CreatedAtUtc = _time.GetUtcNow()
        }, ct).ConfigureAwait(false);

        return ConnectOperationResult<RadarSubscriptionDto>.Ok(MapSub(saved));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<bool>> DeleteSubscriptionAsync(User user, Guid subscriptionId, CancellationToken ct)
    {
        var deleted = await _store.DeleteSubscriptionAsync(subscriptionId, user.Id, ct).ConfigureAwait(false);
        return deleted
            ? ConnectOperationResult<bool>.Ok(true)
            : ConnectOperationResult<bool>.NotFound("Subscription not found.");
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<RadarFeedResponseDto>> GetFeedAsync(User user, bool unreadOnly, int limit, CancellationToken ct)
    {
        if (!_config.Current.EnableReleaseRadar)
        {
            return ConnectOperationResult<RadarFeedResponseDto>.Forbidden("Release radar is disabled.");
        }

        var all = await _store.GetFeedAsync(user.Id, ct).ConfigureAwait(false);
        var unread = all.Count(e => !e.IsRead);
        var filtered = unreadOnly ? all.Where(e => !e.IsRead).ToList() : all;

        var mayLock = ConnectHelper.MayManageReleases(user, _config.Current);
        var items = filtered.Take(Math.Clamp(limit, 1, 100))
            .Select(e =>
            {
                var item = ConnectHelper.GetAccessibleItem(_libraryManager, e.ItemId, user);
                return new RadarFeedItemDto
                {
                    Id = e.Id,
                    ItemId = e.ItemId,
                    Item = ConnectHelper.ToItemSummary(item, e.ItemId),
                    Headline = e.Headline,
                    Reason = e.Reason,
                    BundledCount = Math.Max(1, e.BundledItemIds.Count),
                    LockableItemIds = mayLock
                        ? e.BundledItemIds.Where(id => ConnectHelper.GetAccessibleItem(_libraryManager, id, user) is { } i && ReleaseService.IsLockable(i)).ToList()
                        : [],
                    UpdatedAtUtc = e.UpdatedAtUtc,
                    IsRead = e.IsRead
                };
            })
            .ToList();

        return ConnectOperationResult<RadarFeedResponseDto>.Ok(new RadarFeedResponseDto
        {
            Items = items,
            TotalRecordCount = filtered.Count,
            UnreadCount = unread
        });
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<int>> MarkAllReadAsync(User user, CancellationToken ct)
    {
        var count = await _store.MarkAllFeedReadAsync(user.Id, ct).ConfigureAwait(false);
        return ConnectOperationResult<int>.Ok(count);
    }

    /// <inheritdoc />
    public async Task OnItemAddedAsync(BaseItem item, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableReleaseRadar || item.Id == Guid.Empty)
        {
            return;
        }

        var kind = item.GetBaseItemKind();
        if (kind is not (BaseItemKind.Episode or BaseItemKind.Movie or BaseItemKind.MusicAlbum or BaseItemKind.Book or BaseItemKind.AudioBook))
        {
            return;
        }

        var allSubs = await _store.GetSubscriptionsAsync(null, ct).ConfigureAwait(false);
        var subsByUser = allSubs.GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.ToList());
        var now = _time.GetUtcNow();

        var ep = item as Episode;
        var seriesId = ep?.SeriesId ?? Guid.Empty;
        var primaryItemId = seriesId != Guid.Empty ? seriesId : item.Id;
        var bundleKey = seriesId != Guid.Empty
            ? $"series:{seriesId:N}:s{ep?.ParentIndexNumber ?? 0}"
            : $"item:{item.Id:N}";

        IReadOnlyList<string> credits = allSubs.Any(s => s.Kind is "Artist" or "Author" or "Person")
            ?
            [
                .. _libraryManager.GetPeople(item).Select(p => p.Name),
                .. (item as IHasAlbumArtist)?.AlbumArtists ?? [],
                .. (item as IHasArtist)?.Artists ?? []
            ]
            : [];

        var webhookTriggered = false;
        string? webhookHeadline = null;

        foreach (var user in _userManager.GetUsers())
        {
            if (ConnectHelper.IsDisabled(user))
            {
                continue;
            }

            if (ConnectHelper.GetAccessibleItem(_libraryManager, item.Id, user) is null)
            {
                continue;
            }

            var reason = FindMatchReason(item, seriesId, credits, subsByUser.GetValueOrDefault(user.Id));
            if (reason is null && seriesId != Guid.Empty)
            {
                var prefs = await _messageService.GetPreferencesAsync(user, ct).ConfigureAwait(false);
                if (prefs.AutoTrackWatchedSeries && HasWatchedOrFavoritedSeries(user, seriesId))
                {
                    reason = "Deine Serie";
                }
            }

            if (reason is null)
            {
                continue;
            }

            var initialHeadline = BuildHeadline(item, ep, 1);
            var ev = await _store.UpsertBundledEventAsync(
                user.Id, bundleKey, primaryItemId, item.Id, initialHeadline, reason, now, ct).ConfigureAwait(false);

            if (ev.BundledItemIds.Count > 1)
            {
                var bundledHeadline = BuildHeadline(item, ep, ev.BundledItemIds.Count);
                ev = await _store.UpsertBundledEventAsync(
                    user.Id, bundleKey, primaryItemId, item.Id, bundledHeadline, reason, now, ct).ConfigureAwait(false);
            }

            if (ev.BundledItemIds.Count == 1)
            {
                webhookTriggered = true;
                webhookHeadline = ev.Headline;
                if (cfg.EnableLiveNotifications)
                {
                    var prefs = await _messageService.GetPreferencesAsync(user, ct).ConfigureAwait(false);
                    if (prefs.ReceiveLiveNotifications)
                    {
                        await _notifications.NotifyUserAsync(
                            user.Id,
                            user.Id,
                            "Neu auf deinem Server",
                            ev.Headline,
                            new Dictionary<string, string>
                            {
                                ["SchildiConnectKind"] = "ReleaseRadar",
                                ["SchildiItemId"] = primaryItemId.ToString("N")
                            },
                            ct).ConfigureAwait(false);
                    }
                }
            }
        }

        if (webhookTriggered && !string.IsNullOrWhiteSpace(cfg.RadarWebhookUrl) && webhookHeadline is not null)
        {
            await _notifications.SendWebhookAsync(cfg.RadarWebhookUrl.Trim(), "SchildiConnect Neuheit", webhookHeadline, ct).ConfigureAwait(false);
        }
    }

    private string? FindMatchReason(BaseItem item, Guid seriesId, IReadOnlyList<string> credits, List<RadarSubscriptionRecord>? subs)
    {
        if (subs is null || subs.Count == 0)
        {
            return null;
        }

        var parentId = item.ParentId;
        var genres = item.Genres ?? [];

        foreach (var sub in subs)
        {
            if (string.Equals(sub.Kind, "Series", StringComparison.OrdinalIgnoreCase)
                && sub.TargetId.HasValue
                && (sub.TargetId.Value == seriesId || sub.TargetId.Value == item.Id))
            {
                return $"Abonniert: {sub.TargetName}";
            }

            if (string.Equals(sub.Kind, "Genre", StringComparison.OrdinalIgnoreCase)
                && genres.Any(g => string.Equals(g, sub.TargetName, StringComparison.OrdinalIgnoreCase)))
            {
                return $"Genre: {sub.TargetName}";
            }

            if (sub.Kind is "Artist" or "Author" or "Person"
                && sub.TargetId.HasValue
                && (sub.TargetId.Value == parentId || sub.TargetId.Value == item.Id
                    || credits.Contains(sub.TargetName, StringComparer.OrdinalIgnoreCase)))
            {
                return $"Folgt: {sub.TargetName}";
            }
        }

        return null;
    }

    /// <summary>
    /// Asks the database: during a scan the cached series may carry outdated user data, and Jellyfin never marks
    /// a series itself as played when somebody watches its episodes.
    /// </summary>
    private bool HasWatchedOrFavoritedSeries(User user, Guid seriesId) =>
        _libraryManager.GetItemList(new InternalItemsQuery(user) { ItemIds = [seriesId], IsFavorite = true, Limit = 1 }).Count > 0
        || _libraryManager.GetItemList(new InternalItemsQuery(user) { AncestorIds = [seriesId], IncludeItemTypes = [BaseItemKind.Episode], IsPlayed = true, Limit = 1 }).Count > 0;

    private static string BuildHeadline(BaseItem item, Episode? ep, int bundledCount)
    {
        if (ep is not null && !string.IsNullOrWhiteSpace(ep.SeriesName))
        {
            // Without metadata, the name is just the file name.
            var title = ep.Name == Path.GetFileNameWithoutExtension(ep.Path) ? string.Empty : $" „{ep.Name}“";
            var seasonLabel = ep.ParentIndexNumber.HasValue ? $"Staffel {ep.ParentIndexNumber.Value}" : "Neue Folgen";
            return bundledCount > 1
                ? $"{ep.SeriesName} · {seasonLabel} ({bundledCount} Folgen neu)"
                : $"{ep.SeriesName} · S{ep.ParentIndexNumber ?? 1}E{ep.IndexNumber ?? 1}{title}";
        }

        return $"Neu verfügbar: {item.Name}";
    }

    private static RadarSubscriptionDto MapSub(RadarSubscriptionRecord r) => new()
    {
        Id = r.Id,
        Kind = r.Kind,
        TargetId = r.TargetId,
        TargetName = r.TargetName,
        CreatedAtUtc = r.CreatedAtUtc
    };
}
