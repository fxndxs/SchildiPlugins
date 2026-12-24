using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>Handles direct recommendations, quick reactions, share links, and connect preferences.</summary>
public interface IMessageService
{
    /// <summary>Returns plugin capabilities and feature flags.</summary>
    ConnectPluginInfoDto GetPluginInfo(User? currentUser);

    /// <summary>Lists reachable recipients on the server (optionally filtered by item access).</summary>
    Task<IReadOnlyList<ConnectUserDto>> GetRecipientsAsync(User currentUser, Guid? itemId, CancellationToken ct);

    /// <summary>Sends direct recommendations to one or more server users.</summary>
    Task<ConnectOperationResult<SendMessageResponseDto>> SendMessagesAsync(User sender, SendMessageRequest request, CancellationToken ct);

    /// <summary>Gets paginated inbox recommendations.</summary>
    Task<ConnectOperationResult<MessageListResponseDto>> GetInboxAsync(User user, bool unreadOnly, int startIndex, int limit, CancellationToken ct);

    /// <summary>Gets paginated sent recommendations.</summary>
    Task<ConnectOperationResult<MessageListResponseDto>> GetSentAsync(User user, int startIndex, int limit, CancellationToken ct);

    /// <summary>Marks a single inbox recommendation as read.</summary>
    Task<ConnectOperationResult<DirectMessageDto>> MarkReadAsync(User user, Guid messageId, CancellationToken ct);

    /// <summary>Marks all unread recommendations as read.</summary>
    Task<ConnectOperationResult<int>> MarkAllReadAsync(User user, CancellationToken ct);

    /// <summary>Records a recipient reaction/reply and notifies the original sender.</summary>
    Task<ConnectOperationResult<DirectMessageDto>> ReactToMessageAsync(User user, Guid messageId, ReactToMessageRequest request, CancellationToken ct);

    /// <summary>Deletes or hides a recommendation.</summary>
    Task<ConnectOperationResult<bool>> DeleteMessageAsync(User user, Guid messageId, CancellationToken ct);

    /// <summary>Creates a privacy-preserving short share link.</summary>
    Task<ConnectOperationResult<ShareLinkDto>> CreateShareAsync(User user, CreateShareLinkRequest request, CancellationToken ct);

    /// <summary>Lists caller's active share links.</summary>
    Task<ConnectOperationResult<IReadOnlyList<ShareLinkDto>>> GetMySharesAsync(User user, CancellationToken ct);

    /// <summary>Resolves a share link for an authenticated user (enforcing item permissions).</summary>
    Task<ConnectOperationResult<ShareLinkDto>> ResolveShareAsync(User user, string code, CancellationToken ct);

    /// <summary>Revokes a share link.</summary>
    Task<ConnectOperationResult<bool>> RevokeShareAsync(User user, string code, CancellationToken ct);

    /// <summary>Returns minimal privacy-safe data for the anonymous HTML share bridge.</summary>
    Task<BridgeRenderData?> GetShareBridgeAsync(string code, CancellationToken ct);

    /// <summary>Gets effective connect privacy preferences.</summary>
    Task<ConnectPreferencesDto> GetPreferencesAsync(User user, CancellationToken ct);

    /// <summary>Updates user connect privacy preferences.</summary>
    Task<ConnectOperationResult<ConnectPreferencesDto>> UpdatePreferencesAsync(User user, UpdateConnectPreferencesRequest request, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IMessageService"/>.</summary>
public sealed class MessageService : IMessageService
{
    private static readonly HashSet<string> ValidReactionKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "Watched", "Watchlisted", "Thanks", "Reply"
    };

    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IServerApplicationHost _serverHost;
    private readonly IMessageStore _store;
    private readonly IConnectConfigurationProvider _config;
    private readonly ILiveNotificationDispatcher _notifications;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="MessageService"/>.</summary>
    public MessageService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IServerApplicationHost serverHost,
        IMessageStore store,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications)
        : this(userManager, libraryManager, serverHost, store, config, notifications, TimeProvider.System)
    {
    }

    internal MessageService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IServerApplicationHost serverHost,
        IMessageStore store,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications,
        TimeProvider time)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _serverHost = serverHost;
        _store = store;
        _config = config;
        _notifications = notifications;
        _time = time;
    }

    /// <inheritdoc />
    public ConnectPluginInfoDto GetPluginInfo(User? currentUser)
    {
        var cfg = _config.Current;
        var isAdmin = currentUser is not null && ConnectHelper.IsAdmin(currentUser);
        return new ConnectPluginInfoDto
        {
            PluginName = "SchildiConnect",
            Version = _config.PluginVersion,
            ServerId = _serverHost.SystemId ?? string.Empty,
            ServerName = _serverHost.FriendlyName ?? "Jellyfin",
            PublicBaseUrl = cfg.GetNormalizedPublicBaseUrl(),
            SeerrUrl = cfg.GetNormalizedSeerrUrl(),
            DirectMessagesEnabled = cfg.EnableDirectMessages,
            ShareLinksEnabled = cfg.EnableShareLinks,
            VotingEnabled = cfg.EnableVoting,
            IssueReportsEnabled = cfg.EnableIssueReports,
            MediaRequestsEnabled = cfg.EnableMediaRequests,
            AnnouncementsEnabled = cfg.EnableAnnouncements,
            ReleaseRadarEnabled = cfg.EnableReleaseRadar,
            LiveNotificationsEnabled = cfg.EnableLiveNotifications,
            AllowUserPrivacyOverrides = cfg.AllowUserPrivacyOverrides,
            LockNewItems = currentUser is not null && ConnectHelper.MayManageReleases(currentUser, cfg) ? cfg.LockNewItems : null,
            IsAdmin = isAdmin,
            MaxMessageLength = cfg.GetEffectiveMaxMessageLength(),
            MaxRecipientsPerSend = cfg.GetEffectiveMaxRecipients(),
            DefaultShareExpirationDays = cfg.GetEffectiveDefaultShareExpirationDays()
        };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ConnectUserDto>> GetRecipientsAsync(User currentUser, Guid? itemId, CancellationToken ct)
    {
        var cfg = _config.Current;
        var list = new List<ConnectUserDto>();
        foreach (var candidate in _userManager.GetUsers())
        {
            if (candidate.Id == currentUser.Id || ConnectHelper.IsDisabled(candidate) || ConnectHelper.IsHidden(candidate))
            {
                continue;
            }

            var prefs = await GetPreferencesAsync(candidate, ct).ConfigureAwait(false);
            if (!prefs.AcceptMessages)
            {
                continue;
            }

            if (itemId.HasValue && itemId.Value != Guid.Empty
                && ConnectHelper.GetAccessibleItem(_libraryManager, itemId.Value, candidate) is null)
            {
                continue;
            }

            list.Add(ConnectHelper.ToUserDto(candidate, candidate.Id));
        }

        return list.OrderBy(u => u.UserName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<SendMessageResponseDto>> SendMessagesAsync(User sender, SendMessageRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableDirectMessages)
        {
            return ConnectOperationResult<SendMessageResponseDto>.Forbidden("Direct messages are disabled on this server.");
        }

        if (request.RecipientUserIds is null || request.RecipientUserIds.Count == 0)
        {
            return ConnectOperationResult<SendMessageResponseDto>.BadRequest("At least one recipient is required.");
        }

        var item = ConnectHelper.GetAccessibleItem(_libraryManager, request.ItemId, sender);
        if (item is null)
        {
            return ConnectOperationResult<SendMessageResponseDto>.NotFound("Item not found or not accessible.");
        }

        var distinctRecipients = request.RecipientUserIds.Distinct().Take(cfg.GetEffectiveMaxRecipients()).ToList();
        var note = ConnectHelper.NormalizeOptionalText(request.Text, cfg.GetEffectiveMaxMessageLength());
        var ticks = request.StartPositionTicks is > 0 ? request.StartPositionTicks : null;
        var now = _time.GetUtcNow();

        var records = new List<DirectMessageRecord>();
        var dtos = new List<DirectMessageDto>();
        var skipped = new List<Guid>();

        foreach (var rid in distinctRecipients)
        {
            var recipient = _userManager.GetUserById(rid);
            if (recipient is null || recipient.Id == sender.Id || ConnectHelper.IsDisabled(recipient))
            {
                skipped.Add(rid);
                continue;
            }

            var prefs = await GetPreferencesAsync(recipient, ct).ConfigureAwait(false);
            if (!prefs.AcceptMessages || ConnectHelper.GetAccessibleItem(_libraryManager, item.Id, recipient) is null)
            {
                skipped.Add(rid);
                continue;
            }

            var rec = new DirectMessageRecord
            {
                Id = Guid.NewGuid(),
                ItemId = item.Id,
                SenderUserId = sender.Id,
                RecipientUserId = recipient.Id,
                Text = note,
                IsSpoiler = request.IsSpoiler && !string.IsNullOrEmpty(note),
                StartPositionTicks = ticks,
                CreatedAtUtc = now
            };
            records.Add(rec);
            dtos.Add(MapMessage(rec, sender, item));
        }

        await _store.AddMessagesAsync(records, ct).ConfigureAwait(false);

        if (cfg.EnableLiveNotifications)
        {
            foreach (var dto in dtos)
            {
                var recipient = _userManager.GetUserById(dto.Recipient.UserId);
                if (recipient is null)
                {
                    continue;
                }

                var prefs = await GetPreferencesAsync(recipient, ct).ConfigureAwait(false);
                if (prefs.ReceiveLiveNotifications)
                {
                    await _notifications.NotifyRecommendationAsync(dto, ct).ConfigureAwait(false);
                }
            }
        }

        return ConnectOperationResult<SendMessageResponseDto>.Ok(new SendMessageResponseDto
        {
            Messages = dtos,
            SkippedRecipientUserIds = skipped
        });
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<MessageListResponseDto>> GetInboxAsync(User user, bool unreadOnly, int startIndex, int limit, CancellationToken ct)
    {
        if (!_config.Current.EnableDirectMessages)
        {
            return ConnectOperationResult<MessageListResponseDto>.Forbidden("Direct messages are disabled.");
        }

        var all = await _store.GetInboxAsync(user.Id, ct).ConfigureAwait(false);
        var unreadCount = all.Count(m => m.ReadAtUtc is null);
        var filtered = unreadOnly ? all.Where(m => m.ReadAtUtc is null).ToList() : all;
        var page = filtered.Skip(Math.Max(0, startIndex)).Take(Math.Clamp(limit, 1, 100))
            .Select(r => MapMessage(r, user, ConnectHelper.GetAccessibleItem(_libraryManager, r.ItemId, user)))
            .ToList();

        return ConnectOperationResult<MessageListResponseDto>.Ok(new MessageListResponseDto
        {
            Items = page,
            TotalRecordCount = filtered.Count,
            UnreadCount = unreadCount
        });
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<MessageListResponseDto>> GetSentAsync(User user, int startIndex, int limit, CancellationToken ct)
    {
        if (!_config.Current.EnableDirectMessages)
        {
            return ConnectOperationResult<MessageListResponseDto>.Forbidden("Direct messages are disabled.");
        }

        var inbox = await _store.GetInboxAsync(user.Id, ct).ConfigureAwait(false);
        var sent = await _store.GetSentAsync(user.Id, ct).ConfigureAwait(false);
        var page = sent.Skip(Math.Max(0, startIndex)).Take(Math.Clamp(limit, 1, 100))
            .Select(r => MapMessage(r, user, ConnectHelper.GetAccessibleItem(_libraryManager, r.ItemId, user)))
            .ToList();

        return ConnectOperationResult<MessageListResponseDto>.Ok(new MessageListResponseDto
        {
            Items = page,
            TotalRecordCount = sent.Count,
            UnreadCount = inbox.Count(m => m.ReadAtUtc is null)
        });
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<DirectMessageDto>> MarkReadAsync(User user, Guid messageId, CancellationToken ct)
    {
        var updated = await _store.MarkReadAsync(messageId, user.Id, _time.GetUtcNow(), ct).ConfigureAwait(false);
        if (updated is null)
        {
            return ConnectOperationResult<DirectMessageDto>.NotFound("Message not found.");
        }

        return ConnectOperationResult<DirectMessageDto>.Ok(
            MapMessage(updated, user, ConnectHelper.GetAccessibleItem(_libraryManager, updated.ItemId, user)));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<int>> MarkAllReadAsync(User user, CancellationToken ct)
    {
        var count = await _store.MarkAllReadAsync(user.Id, _time.GetUtcNow(), ct).ConfigureAwait(false);
        return ConnectOperationResult<int>.Ok(count);
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<DirectMessageDto>> ReactToMessageAsync(User user, Guid messageId, ReactToMessageRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableDirectMessages)
        {
            return ConnectOperationResult<DirectMessageDto>.Forbidden("Direct messages are disabled.");
        }

        var kind = string.IsNullOrWhiteSpace(request.Kind) || !ValidReactionKinds.Contains(request.Kind)
            ? "Thanks"
            : request.Kind.Trim();
        var note = ConnectHelper.NormalizeOptionalText(request.Note, cfg.GetEffectiveMaxMessageLength());

        var updated = await _store.SetReactionAsync(messageId, user.Id, kind, note, _time.GetUtcNow(), ct).ConfigureAwait(false);
        if (updated is null)
        {
            return ConnectOperationResult<DirectMessageDto>.NotFound("Message not found.");
        }

        var item = ConnectHelper.GetAccessibleItem(_libraryManager, updated.ItemId, user);
        var dto = MapMessage(updated, user, item);

        if (cfg.EnableLiveNotifications)
        {
            var originalSender = _userManager.GetUserById(updated.SenderUserId);
            if (originalSender is not null)
            {
                var prefs = await GetPreferencesAsync(originalSender, ct).ConfigureAwait(false);
                if (prefs.ReceiveLiveNotifications)
                {
                    var label = kind switch
                    {
                        "Watched" => "hat deine Empfehlung geschaut",
                        "Watchlisted" => "hat deine Empfehlung gemerkt",
                        "Reply" => "hat auf deine Empfehlung geantwortet",
                        _ => "bedankt sich für deine Empfehlung"
                    };
                    var body = string.IsNullOrEmpty(note)
                        ? $"{user.Username} {label}: „{dto.Item.Name}“"
                        : $"{user.Username}: „{note}“ ({dto.Item.Name})";
                    await _notifications.NotifyUserAsync(
                        originalSender.Id,
                        user.Id,
                        "Antwort auf deine Empfehlung",
                        body,
                        new Dictionary<string, string>
                        {
                            ["SchildiConnectKind"] = "MessageReaction",
                            ["SchildiMessageId"] = updated.Id.ToString("N"),
                            ["SchildiItemId"] = updated.ItemId.ToString("N")
                        },
                        ct).ConfigureAwait(false);
                }
            }
        }

        return ConnectOperationResult<DirectMessageDto>.Ok(dto);
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<bool>> DeleteMessageAsync(User user, Guid messageId, CancellationToken ct)
    {
        var deleted = await _store.DeleteMessageAsync(messageId, user.Id, ConnectHelper.IsAdmin(user), ct).ConfigureAwait(false);
        return deleted
            ? ConnectOperationResult<bool>.Ok(true)
            : ConnectOperationResult<bool>.NotFound("Message not found.");
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<ShareLinkDto>> CreateShareAsync(User user, CreateShareLinkRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableShareLinks)
        {
            return ConnectOperationResult<ShareLinkDto>.Forbidden("Share links are disabled.");
        }

        var item = ConnectHelper.GetAccessibleItem(_libraryManager, request.ItemId, user);
        if (item is null)
        {
            return ConnectOperationResult<ShareLinkDto>.NotFound("Item not found or not accessible.");
        }

        var now = _time.GetUtcNow();
        var expiryDays = request.ExpiresInDays.HasValue
            ? Math.Clamp(request.ExpiresInDays.Value, 0, 365)
            : cfg.GetEffectiveDefaultShareExpirationDays();
        var note = ConnectHelper.NormalizeOptionalText(request.Text, cfg.GetEffectiveMaxMessageLength());

        var record = new ShareLinkRecord
        {
            Code = ConnectHelper.GenerateShortCode(),
            ItemId = item.Id,
            CreatorUserId = user.Id,
            Text = note,
            IsSpoiler = request.IsSpoiler && !string.IsNullOrEmpty(note),
            StartPositionTicks = request.StartPositionTicks is > 0 ? request.StartPositionTicks : null,
            CreatedAtUtc = now,
            ExpiresAtUtc = expiryDays > 0 ? now.AddDays(expiryDays) : null
        };

        await _store.AddShareAsync(record, ct).ConfigureAwait(false);
        return ConnectOperationResult<ShareLinkDto>.Ok(MapShare(record, user, item));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IReadOnlyList<ShareLinkDto>>> GetMySharesAsync(User user, CancellationToken ct)
    {
        if (!_config.Current.EnableShareLinks)
        {
            return ConnectOperationResult<IReadOnlyList<ShareLinkDto>>.Forbidden("Share links are disabled.");
        }

        var now = _time.GetUtcNow();
        var shares = await _store.GetSharesByCreatorAsync(user.Id, ct).ConfigureAwait(false);
        var active = shares
            .Where(s => !s.ExpiresAtUtc.HasValue || s.ExpiresAtUtc.Value > now)
            .Select(s => MapShare(s, user, ConnectHelper.GetAccessibleItem(_libraryManager, s.ItemId, user)))
            .ToList();

        return ConnectOperationResult<IReadOnlyList<ShareLinkDto>>.Ok(active);
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<ShareLinkDto>> ResolveShareAsync(User user, string code, CancellationToken ct)
    {
        if (!_config.Current.EnableShareLinks)
        {
            return ConnectOperationResult<ShareLinkDto>.Forbidden("Share links are disabled.");
        }

        var share = await _store.GetShareAsync(code, ct).ConfigureAwait(false);
        if (share is null || (share.ExpiresAtUtc.HasValue && share.ExpiresAtUtc.Value <= _time.GetUtcNow()))
        {
            return ConnectOperationResult<ShareLinkDto>.NotFound("Share link not found or expired.");
        }

        var item = ConnectHelper.GetAccessibleItem(_libraryManager, share.ItemId, user);
        if (item is null)
        {
            return ConnectOperationResult<ShareLinkDto>.NotFound("Item not accessible for this account.");
        }

        return ConnectOperationResult<ShareLinkDto>.Ok(MapShare(share, user, item));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<bool>> RevokeShareAsync(User user, string code, CancellationToken ct)
    {
        var deleted = await _store.DeleteShareAsync(code, user.Id, ConnectHelper.IsAdmin(user), ct).ConfigureAwait(false);
        return deleted
            ? ConnectOperationResult<bool>.Ok(true)
            : ConnectOperationResult<bool>.NotFound("Share link not found.");
    }

    /// <inheritdoc />
    public async Task<BridgeRenderData?> GetShareBridgeAsync(string code, CancellationToken ct)
    {
        if (!_config.Current.EnableShareLinks || string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var share = await _store.GetShareAsync(code.Trim(), ct).ConfigureAwait(false);
        if (share is null || (share.ExpiresAtUtc.HasValue && share.ExpiresAtUtc.Value <= _time.GetUtcNow()))
        {
            return null;
        }

        return new BridgeRenderData
        {
            Code = share.Code,
            ServerId = _serverHost.SystemId ?? string.Empty,
            ServerName = _serverHost.FriendlyName ?? "Jellyfin",
            ItemId = share.ItemId
        };
    }

    /// <inheritdoc />
    public async Task<ConnectPreferencesDto> GetPreferencesAsync(User user, CancellationToken ct)
    {
        var cfg = _config.Current;
        var saved = await _store.GetPreferencesAsync(user.Id, ct).ConfigureAwait(false);
        var canOverride = cfg.AllowUserPrivacyOverrides;
        return new ConnectPreferencesDto
        {
            AcceptMessages = canOverride && saved?.AcceptMessages is bool am ? am : cfg.EnableDirectMessages,
            ReceiveLiveNotifications = canOverride && saved?.ReceiveLiveNotifications is bool rl ? rl : cfg.EnableLiveNotifications,
            AutoTrackWatchedSeries = canOverride && saved?.AutoTrackWatchedSeries is bool at ? at : true,
            CanOverride = canOverride,
            AcceptMessagesOverride = saved?.AcceptMessages,
            ReceiveLiveNotificationsOverride = saved?.ReceiveLiveNotifications,
            AutoTrackWatchedSeriesOverride = saved?.AutoTrackWatchedSeries
        };
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<ConnectPreferencesDto>> UpdatePreferencesAsync(User user, UpdateConnectPreferencesRequest request, CancellationToken ct)
    {
        if (!_config.Current.AllowUserPrivacyOverrides)
        {
            return ConnectOperationResult<ConnectPreferencesDto>.Forbidden("User privacy overrides are disabled by server policy.");
        }

        await _store.SavePreferencesAsync(new UserConnectPreferencesRecord
        {
            UserId = user.Id,
            AcceptMessages = request.AcceptMessages,
            ReceiveLiveNotifications = request.ReceiveLiveNotifications,
            AutoTrackWatchedSeries = request.AutoTrackWatchedSeries
        }, ct).ConfigureAwait(false);

        return ConnectOperationResult<ConnectPreferencesDto>.Ok(await GetPreferencesAsync(user, ct).ConfigureAwait(false));
    }

    private DirectMessageDto MapMessage(DirectMessageRecord r, User viewer, BaseItem? item) => new()
    {
        Id = r.Id,
        ItemId = r.ItemId,
        Item = ConnectHelper.ToItemSummary(item, r.ItemId),
        Sender = ConnectHelper.ToUserDto(_userManager.GetUserById(r.SenderUserId), r.SenderUserId),
        Recipient = ConnectHelper.ToUserDto(_userManager.GetUserById(r.RecipientUserId), r.RecipientUserId),
        Text = r.Text,
        IsSpoiler = r.IsSpoiler,
        StartPositionTicks = r.StartPositionTicks,
        CreatedAtUtc = r.CreatedAtUtc,
        ReadAtUtc = r.ReadAtUtc,
        Reaction = string.IsNullOrEmpty(r.ReactionKind)
            ? null
            : new MessageReactionDto
            {
                Kind = r.ReactionKind,
                Note = r.ReactionNote,
                UpdatedAtUtc = r.ReactionUpdatedAtUtc ?? r.CreatedAtUtc
            },
        CanDelete = viewer.Id == r.RecipientUserId || viewer.Id == r.SenderUserId || ConnectHelper.IsAdmin(viewer)
    };

    private ShareLinkDto MapShare(ShareLinkRecord r, User viewer, BaseItem? item)
    {
        var serverId = _serverHost.SystemId ?? string.Empty;
        var sharePath = $"/SchildiConnect/s/{r.Code}";
        var pub = _config.Current.GetNormalizedPublicBaseUrl();
        var appUri = string.IsNullOrEmpty(serverId)
            ? $"schildi://share/{r.Code}"
            : $"schildi://share/{r.Code}?serverId={Uri.EscapeDataString(serverId)}";
        var webPath = string.IsNullOrEmpty(serverId)
            ? $"/web/#/details?id={r.ItemId:N}"
            : $"/web/#/details?id={r.ItemId:N}&serverId={Uri.EscapeDataString(serverId)}";

        return new ShareLinkDto
        {
            Code = r.Code,
            SharePath = sharePath,
            PublicUrl = pub is not null ? $"{pub}{sharePath}" : null,
            AppUri = appUri,
            WebPath = webPath,
            ServerId = serverId,
            ItemId = r.ItemId,
            Item = ConnectHelper.ToItemSummary(item, r.ItemId),
            Creator = ConnectHelper.ToUserDto(_userManager.GetUserById(r.CreatorUserId), r.CreatorUserId),
            Text = r.Text,
            IsSpoiler = r.IsSpoiler,
            StartPositionTicks = r.StartPositionTicks,
            CreatedAtUtc = r.CreatedAtUtc,
            ExpiresAtUtc = r.ExpiresAtUtc,
            CanDelete = viewer.Id == r.CreatorUserId || ConnectHelper.IsAdmin(viewer)
        };
    }
}
