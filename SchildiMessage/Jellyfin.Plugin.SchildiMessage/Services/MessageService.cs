using System.Security.Cryptography;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiMessage.Configuration;
using Jellyfin.Plugin.SchildiMessage.Models;
using Jellyfin.Plugin.SchildiMessage.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiMessage.Services;

/// <summary>
/// Implements SchildiMessage recommendation, short share link, bridge, and preference workflows
/// on top of Jellyfin's native user, library, host, and session managers.
/// </summary>
public sealed class MessageService : IMessageService
{
    private const string ShareCodeAlphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const int ShareCodeLength = 10;

    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IServerApplicationHost _applicationHost;
    private readonly IMessageStore _messageStore;
    private readonly IShareLinkStore _shareLinkStore;
    private readonly IMessagePreferencesStore _preferencesStore;
    private readonly IMessageConfigurationProvider _configProvider;
    private readonly ILiveNotificationDispatcher _notificationDispatcher;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessageService"/> class.
    /// </summary>
    public MessageService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IServerApplicationHost applicationHost,
        IMessageStore messageStore,
        IShareLinkStore shareLinkStore,
        IMessagePreferencesStore preferencesStore,
        IMessageConfigurationProvider configProvider,
        ILiveNotificationDispatcher notificationDispatcher)
        : this(
            userManager,
            libraryManager,
            applicationHost,
            messageStore,
            shareLinkStore,
            preferencesStore,
            configProvider,
            notificationDispatcher,
            TimeProvider.System)
    {
    }

    internal MessageService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IServerApplicationHost applicationHost,
        IMessageStore messageStore,
        IShareLinkStore shareLinkStore,
        IMessagePreferencesStore preferencesStore,
        IMessageConfigurationProvider configProvider,
        ILiveNotificationDispatcher notificationDispatcher,
        TimeProvider timeProvider)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _applicationHost = applicationHost;
        _messageStore = messageStore;
        _shareLinkStore = shareLinkStore;
        _preferencesStore = preferencesStore;
        _configProvider = configProvider;
        _notificationDispatcher = notificationDispatcher;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public MessagePluginInfoDto GetPluginInfo()
    {
        var config = _configProvider.Current;
        return new MessagePluginInfoDto
        {
            PluginName = "SchildiMessage",
            Version = _configProvider.PluginVersion,
            ServerId = _applicationHost.SystemId ?? string.Empty,
            ServerName = _applicationHost.FriendlyName ?? "Jellyfin",
            PublicBaseUrl = config.GetNormalizedPublicBaseUrl(),
            DirectMessagesEnabled = config.EnableDirectMessages,
            ShareLinksEnabled = config.EnableShareLinks,
            LiveNotificationsEnabled = config.SendLiveSessionNotifications,
            AllowUserPrivacyOverrides = config.AllowUserPrivacyOverrides,
            MaxMessageLength = config.GetEffectiveMaxMessageLength(),
            MaxRecipientsPerSend = config.GetEffectiveMaxRecipientsPerSend(),
            DefaultShareExpirationDays = config.GetEffectiveDefaultShareExpirationDays()
        };
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<IReadOnlyList<MessageUserDto>>> GetRecipientsAsync(
        User currentUser,
        Guid? itemId,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableDirectMessages)
        {
            return MessageOperationResult<IReadOnlyList<MessageUserDto>>.Forbidden("Direct messages are disabled on this server.");
        }

        if (itemId.HasValue)
        {
            if (itemId.Value == Guid.Empty)
            {
                return MessageOperationResult<IReadOnlyList<MessageUserDto>>.BadRequest("itemId must not be empty.");
            }

            if (_libraryManager.GetItemById<BaseItem>(itemId.Value, currentUser) is null)
            {
                return MessageOperationResult<IReadOnlyList<MessageUserDto>>.NotFound("Item not found.");
            }
        }

        var allUsers = _userManager.GetUsers().ToList();
        var allPrefs = await _preferencesStore.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var recipients = new List<MessageUserDto>();

        foreach (var candidate in allUsers)
        {
            if (!IsEligibleRecipient(candidate, currentUser.Id, allPrefs, config))
            {
                continue;
            }

            if (itemId.HasValue && _libraryManager.GetItemById<BaseItem>(itemId.Value, candidate) is null)
            {
                continue;
            }

            recipients.Add(ToUserDto(candidate));
        }

        recipients.Sort((a, b) => string.Compare(a.UserName, b.UserName, StringComparison.OrdinalIgnoreCase));
        return MessageOperationResult<IReadOnlyList<MessageUserDto>>.Ok(recipients);
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<SendMessageResponseDto>> SendMessageAsync(
        User currentUser,
        SendMessageRequestDto request,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableDirectMessages)
        {
            return MessageOperationResult<SendMessageResponseDto>.Forbidden("Direct messages are disabled on this server.");
        }

        if (request is null)
        {
            return MessageOperationResult<SendMessageResponseDto>.BadRequest("Request body is required.");
        }

        if (request.ItemId == Guid.Empty)
        {
            return MessageOperationResult<SendMessageResponseDto>.BadRequest("ItemId is required.");
        }

        var item = _libraryManager.GetItemById<BaseItem>(request.ItemId, currentUser);
        if (item is null)
        {
            return MessageOperationResult<SendMessageResponseDto>.NotFound("Item not found.");
        }

        var distinctRecipients = (request.RecipientUserIds ?? [])
            .Where(id => id != Guid.Empty && id != currentUser.Id)
            .Distinct()
            .ToList();

        if (distinctRecipients.Count == 0)
        {
            return MessageOperationResult<SendMessageResponseDto>.BadRequest("At least one other recipient user is required.");
        }

        var maxRecipients = config.GetEffectiveMaxRecipientsPerSend();
        if (distinctRecipients.Count > maxRecipients)
        {
            return MessageOperationResult<SendMessageResponseDto>.BadRequest(
                $"At most {maxRecipients} recipients are allowed per send request.");
        }

        if (!TryNormalizeOptionalText(request.Text, config.GetEffectiveMaxMessageLength(), out var normalizedText, out var textError))
        {
            return MessageOperationResult<SendMessageResponseDto>.BadRequest(textError!);
        }

        if (!TryNormalizeStartPositionTicks(request.StartPositionTicks, item, out var normalizedTicks, out var ticksError))
        {
            return MessageOperationResult<SendMessageResponseDto>.BadRequest(ticksError!);
        }

        var allUsers = _userManager.GetUsers().ToDictionary(u => u.Id);
        var allPrefs = await _preferencesStore.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var nowUtc = _timeProvider.GetUtcNow();

        var recordsToCreate = new List<DirectMessageRecord>();
        var eligibleUsersById = new Dictionary<Guid, User>();
        var skippedIds = new List<Guid>();

        foreach (var recipientId in distinctRecipients)
        {
            if (!allUsers.TryGetValue(recipientId, out var recipient)
                || !IsEligibleRecipient(recipient, currentUser.Id, allPrefs, config)
                || _libraryManager.GetItemById<BaseItem>(item.Id, recipient) is null)
            {
                skippedIds.Add(recipientId);
                continue;
            }

            eligibleUsersById[recipientId] = recipient;
            recordsToCreate.Add(new DirectMessageRecord
            {
                Id = Guid.NewGuid(),
                ItemId = item.Id,
                SenderUserId = currentUser.Id,
                RecipientUserId = recipient.Id,
                Text = normalizedText,
                IsSpoiler = normalizedText is not null && request.IsSpoiler,
                StartPositionTicks = normalizedTicks,
                CreatedAtUtc = nowUtc
            });
        }

        if (recordsToCreate.Count == 0)
        {
            return MessageOperationResult<SendMessageResponseDto>.Forbidden(
                "None of the selected recipients can receive this recommendation.");
        }

        var persisted = await _messageStore.AddRangeAsync(recordsToCreate, cancellationToken).ConfigureAwait(false);
        var senderDto = ToUserDto(currentUser);
        var itemSummary = ToItemSummary(item);

        var createdDtos = new List<DirectMessageDto>(persisted.Count);
        foreach (var record in persisted)
        {
            var recipient = eligibleUsersById[record.RecipientUserId];
            var dto = new DirectMessageDto
            {
                Id = record.Id,
                ItemId = record.ItemId,
                Item = itemSummary,
                Sender = senderDto,
                Recipient = ToUserDto(recipient),
                Text = record.Text,
                IsSpoiler = record.IsSpoiler,
                StartPositionTicks = record.StartPositionTicks,
                CreatedAtUtc = record.CreatedAtUtc,
                ReadAtUtc = record.ReadAtUtc,
                CanDelete = true
            };
            createdDtos.Add(dto);

            if (ShouldSendLiveNotification(recipient.Id, allPrefs, config))
            {
                await _notificationDispatcher.NotifyRecommendationAsync(dto, cancellationToken).ConfigureAwait(false);
            }
        }

        return MessageOperationResult<SendMessageResponseDto>.Ok(new SendMessageResponseDto
        {
            Messages = createdDtos,
            SkippedRecipientUserIds = skippedIds
        });
    }

    /// <inheritdoc />
    public async Task<MessageListResponseDto> GetInboxAsync(
        User currentUser,
        bool unreadOnly,
        int startIndex,
        int limit,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableDirectMessages)
        {
            return new MessageListResponseDto();
        }

        var rawInbox = await _messageStore.GetInboxAsync(currentUser.Id, cancellationToken).ConfigureAwait(false);
        var allUsers = _userManager.GetUsers().ToDictionary(u => u.Id);
        var userDtoCache = new Dictionary<Guid, MessageUserDto>();
        var itemCache = new Dictionary<Guid, BaseItem?>();
        var visible = new List<DirectMessageDto>();
        var unreadCount = 0;

        foreach (var record in rawInbox)
        {
            if (!TryGetVisibleItem(record.ItemId, currentUser, itemCache, out var item))
            {
                continue;
            }

            if (!record.ReadAtUtc.HasValue)
            {
                unreadCount++;
            }

            if (unreadOnly && record.ReadAtUtc.HasValue)
            {
                continue;
            }

            visible.Add(MapMessageDto(record, item!, currentUser, allUsers, userDtoCache));
        }

        var safeStart = Math.Max(0, startIndex);
        var safeLimit = Math.Clamp(limit, 1, 100);
        var page = visible.Skip(safeStart).Take(safeLimit).ToList();

        return new MessageListResponseDto
        {
            Items = page,
            TotalRecordCount = visible.Count,
            UnreadCount = unreadCount
        };
    }

    /// <inheritdoc />
    public async Task<MessageListResponseDto> GetSentAsync(
        User currentUser,
        int startIndex,
        int limit,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableDirectMessages)
        {
            return new MessageListResponseDto();
        }

        var rawSent = await _messageStore.GetSentAsync(currentUser.Id, cancellationToken).ConfigureAwait(false);
        var rawInbox = await _messageStore.GetInboxAsync(currentUser.Id, cancellationToken).ConfigureAwait(false);
        var allUsers = _userManager.GetUsers().ToDictionary(u => u.Id);
        var userDtoCache = new Dictionary<Guid, MessageUserDto>();
        var itemCache = new Dictionary<Guid, BaseItem?>();

        var unreadCount = rawInbox.Count(m =>
            !m.ReadAtUtc.HasValue && TryGetVisibleItem(m.ItemId, currentUser, itemCache, out _));

        var visible = new List<DirectMessageDto>();
        foreach (var record in rawSent)
        {
            if (!TryGetVisibleItem(record.ItemId, currentUser, itemCache, out var item))
            {
                continue;
            }

            visible.Add(MapMessageDto(record, item!, currentUser, allUsers, userDtoCache));
        }

        var safeStart = Math.Max(0, startIndex);
        var safeLimit = Math.Clamp(limit, 1, 100);
        var page = visible.Skip(safeStart).Take(safeLimit).ToList();

        return new MessageListResponseDto
        {
            Items = page,
            TotalRecordCount = visible.Count,
            UnreadCount = unreadCount
        };
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<DirectMessageDto>> MarkReadAsync(
        User currentUser,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        if (!_configProvider.Current.EnableDirectMessages)
        {
            return MessageOperationResult<DirectMessageDto>.Forbidden("Direct messages are disabled on this server.");
        }

        var updated = await _messageStore
            .MarkReadAsync(messageId, currentUser.Id, _timeProvider.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (updated is null)
        {
            return MessageOperationResult<DirectMessageDto>.NotFound("Message not found.");
        }

        var item = _libraryManager.GetItemById<BaseItem>(updated.ItemId, currentUser);
        if (item is null)
        {
            return MessageOperationResult<DirectMessageDto>.NotFound("Item not found.");
        }

        var allUsers = _userManager.GetUsers().ToDictionary(u => u.Id);
        var dto = MapMessageDto(updated, item, currentUser, allUsers, new Dictionary<Guid, MessageUserDto>());
        return MessageOperationResult<DirectMessageDto>.Ok(dto);
    }

    /// <inheritdoc />
    public async Task<int> MarkAllReadAsync(User currentUser, CancellationToken cancellationToken)
    {
        if (!_configProvider.Current.EnableDirectMessages)
        {
            return 0;
        }

        return await _messageStore
            .MarkAllReadAsync(currentUser.Id, _timeProvider.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<bool>> DeleteMessageAsync(
        User currentUser,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        var existing = await _messageStore.GetByIdAsync(messageId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return MessageOperationResult<bool>.NotFound("Message not found.");
        }

        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);
        if (existing.SenderUserId == currentUser.Id || isAdmin)
        {
            await _messageStore.DeleteAsync(messageId, cancellationToken).ConfigureAwait(false);
            return MessageOperationResult<bool>.Ok(true);
        }

        if (existing.RecipientUserId == currentUser.Id)
        {
            if (existing.HiddenByRecipient)
            {
                return MessageOperationResult<bool>.NotFound("Message not found.");
            }

            await _messageStore.HideForRecipientAsync(messageId, currentUser.Id, cancellationToken).ConfigureAwait(false);
            return MessageOperationResult<bool>.Ok(true);
        }

        return MessageOperationResult<bool>.Forbidden("You do not have permission to delete this message.");
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<ShareLinkDto>> CreateShareLinkAsync(
        User currentUser,
        CreateShareLinkRequestDto request,
        string? requestBaseUrl,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.EnableShareLinks)
        {
            return MessageOperationResult<ShareLinkDto>.Forbidden("Share links are disabled on this server.");
        }

        if (request is null || request.ItemId == Guid.Empty)
        {
            return MessageOperationResult<ShareLinkDto>.BadRequest("ItemId is required.");
        }

        var item = _libraryManager.GetItemById<BaseItem>(request.ItemId, currentUser);
        if (item is null)
        {
            return MessageOperationResult<ShareLinkDto>.NotFound("Item not found.");
        }

        if (!TryNormalizeOptionalText(request.Text, config.GetEffectiveMaxMessageLength(), out var normalizedText, out var textError))
        {
            return MessageOperationResult<ShareLinkDto>.BadRequest(textError!);
        }

        if (!TryNormalizeStartPositionTicks(request.StartPositionTicks, item, out var normalizedTicks, out var ticksError))
        {
            return MessageOperationResult<ShareLinkDto>.BadRequest(ticksError!);
        }

        var expirationDays = request.ExpiresInDays ?? config.GetEffectiveDefaultShareExpirationDays();
        if (expirationDays < 0 || expirationDays > 365)
        {
            return MessageOperationResult<ShareLinkDto>.BadRequest("ExpiresInDays must be between 0 and 365.");
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var activeCount = (await _shareLinkStore.GetActiveByCreatorAsync(currentUser.Id, nowUtc, cancellationToken).ConfigureAwait(false)).Count;
        var maxShares = config.GetEffectiveMaxActiveSharesPerUser();
        if (activeCount >= maxShares)
        {
            return MessageOperationResult<ShareLinkDto>.BadRequest(
                $"Maximum number of active share links ({maxShares}) reached. Revoke an old link first.");
        }

        var expiresAtUtc = expirationDays > 0 ? nowUtc.AddDays(expirationDays) : (DateTimeOffset?)null;
        ShareLinkRecord? created = null;

        for (var attempt = 0; attempt < 8; attempt++)
        {
            var candidate = new ShareLinkRecord
            {
                Code = GenerateShareCode(),
                ItemId = item.Id,
                CreatorUserId = currentUser.Id,
                Text = normalizedText,
                IsSpoiler = normalizedText is not null && request.IsSpoiler,
                StartPositionTicks = normalizedTicks,
                CreatedAtUtc = nowUtc,
                ExpiresAtUtc = expiresAtUtc
            };

            if (await _shareLinkStore.TryAddAsync(candidate, cancellationToken).ConfigureAwait(false))
            {
                created = candidate;
                break;
            }
        }

        if (created is null)
        {
            return MessageOperationResult<ShareLinkDto>.BadRequest("Could not allocate a unique share code. Please retry.");
        }

        var allUsers = new Dictionary<Guid, User> { [currentUser.Id] = currentUser };
        var dto = MapShareDto(created, item, currentUser, allUsers, new Dictionary<Guid, MessageUserDto>(), requestBaseUrl);
        return MessageOperationResult<ShareLinkDto>.Ok(dto);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShareLinkDto>> GetMyShareLinksAsync(
        User currentUser,
        string? requestBaseUrl,
        CancellationToken cancellationToken)
    {
        if (!_configProvider.Current.EnableShareLinks)
        {
            return [];
        }

        var nowUtc = _timeProvider.GetUtcNow();
        var records = await _shareLinkStore
            .GetActiveByCreatorAsync(currentUser.Id, nowUtc, cancellationToken)
            .ConfigureAwait(false);

        var allUsers = new Dictionary<Guid, User> { [currentUser.Id] = currentUser };
        var userDtoCache = new Dictionary<Guid, MessageUserDto>();
        var itemCache = new Dictionary<Guid, BaseItem?>();
        var results = new List<ShareLinkDto>(records.Count);

        foreach (var record in records)
        {
            if (!TryGetVisibleItem(record.ItemId, currentUser, itemCache, out var item))
            {
                continue;
            }

            results.Add(MapShareDto(record, item!, currentUser, allUsers, userDtoCache, requestBaseUrl));
        }

        return results;
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<ShareLinkDto>> ResolveShareLinkAsync(
        User currentUser,
        string code,
        string? requestBaseUrl,
        CancellationToken cancellationToken)
    {
        if (!_configProvider.Current.EnableShareLinks)
        {
            return MessageOperationResult<ShareLinkDto>.Forbidden("Share links are disabled on this server.");
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return MessageOperationResult<ShareLinkDto>.BadRequest("Share code is required.");
        }

        var record = await _shareLinkStore.GetByCodeAsync(code.Trim(), cancellationToken).ConfigureAwait(false);
        if (record is null || record.IsExpiredAt(_timeProvider.GetUtcNow()))
        {
            return MessageOperationResult<ShareLinkDto>.NotFound("Share link not found or expired.");
        }

        // Strict native Jellyfin library & parental control check for the requesting user.
        var item = _libraryManager.GetItemById<BaseItem>(record.ItemId, currentUser);
        if (item is null)
        {
            return MessageOperationResult<ShareLinkDto>.NotFound("Shared item is not available for your account.");
        }

        var allUsers = _userManager.GetUsers().ToDictionary(u => u.Id);
        var dto = MapShareDto(record, item, currentUser, allUsers, new Dictionary<Guid, MessageUserDto>(), requestBaseUrl);
        return MessageOperationResult<ShareLinkDto>.Ok(dto);
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<bool>> RevokeShareLinkAsync(
        User currentUser,
        string code,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return MessageOperationResult<bool>.BadRequest("Share code is required.");
        }

        var trimmed = code.Trim();
        var record = await _shareLinkStore.GetByCodeAsync(trimmed, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return MessageOperationResult<bool>.NotFound("Share link not found.");
        }

        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);
        if (record.CreatorUserId != currentUser.Id && !isAdmin)
        {
            return MessageOperationResult<bool>.Forbidden("You can only revoke your own share links.");
        }

        await _shareLinkStore.DeleteAsync(trimmed, cancellationToken).ConfigureAwait(false);
        return MessageOperationResult<bool>.Ok(true);
    }

    /// <inheritdoc />
    public async Task<ShareBridgeViewModel?> GetShareBridgeAsync(string code, CancellationToken cancellationToken)
    {
        if (!_configProvider.Current.EnableShareLinks || string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var record = await _shareLinkStore.GetByCodeAsync(code.Trim(), cancellationToken).ConfigureAwait(false);
        if (record is null || record.IsExpiredAt(_timeProvider.GetUtcNow()))
        {
            return null;
        }

        return new ShareBridgeViewModel
        {
            Code = record.Code,
            ItemId = record.ItemId,
            ServerId = _applicationHost.SystemId ?? string.Empty,
            ServerName = string.IsNullOrWhiteSpace(_applicationHost.FriendlyName)
                ? "Jellyfin"
                : _applicationHost.FriendlyName
        };
    }

    /// <inheritdoc />
    public async Task<MessageUserPreferencesDto> GetUserPreferencesAsync(User currentUser, CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        var saved = await _preferencesStore.GetAsync(currentUser.Id, cancellationToken).ConfigureAwait(false);
        return BuildPreferencesDto(saved, config);
    }

    /// <inheritdoc />
    public async Task<MessageOperationResult<MessageUserPreferencesDto>> UpdateUserPreferencesAsync(
        User currentUser,
        UpdateMessageUserPreferencesRequestDto request,
        CancellationToken cancellationToken)
    {
        var config = _configProvider.Current;
        if (!config.AllowUserPrivacyOverrides)
        {
            return MessageOperationResult<MessageUserPreferencesDto>.Forbidden(
                "User privacy overrides are disabled by the server administrator.");
        }

        if (request is null)
        {
            return MessageOperationResult<MessageUserPreferencesDto>.BadRequest("Request body is required.");
        }

        var record = new MessageUserPreferencesRecord
        {
            AcceptMessages = request.AcceptMessages,
            ReceiveLiveNotifications = request.ReceiveLiveNotifications
        };

        await _preferencesStore.SetAsync(currentUser.Id, record, cancellationToken).ConfigureAwait(false);
        return MessageOperationResult<MessageUserPreferencesDto>.Ok(BuildPreferencesDto(record.IsEmpty ? null : record, config));
    }

    private static MessageUserPreferencesDto BuildPreferencesDto(
        MessageUserPreferencesRecord? saved,
        PluginConfiguration config)
    {
        var canOverride = config.AllowUserPrivacyOverrides;
        var acceptOverride = canOverride ? saved?.AcceptMessages : null;
        var liveOverride = canOverride ? saved?.ReceiveLiveNotifications : null;

        var acceptEffective = config.EnableDirectMessages && (acceptOverride ?? true);
        var liveEffective = acceptEffective && config.SendLiveSessionNotifications && (liveOverride ?? true);

        return new MessageUserPreferencesDto
        {
            AcceptMessages = acceptEffective,
            ReceiveLiveNotifications = liveEffective,
            CanOverride = canOverride,
            AcceptMessagesOverride = acceptOverride,
            ReceiveLiveNotificationsOverride = liveOverride
        };
    }

    private static bool IsEligibleRecipient(
        User candidate,
        Guid senderUserId,
        IReadOnlyDictionary<Guid, MessageUserPreferencesRecord> allPrefs,
        PluginConfiguration config)
    {
        if (candidate.Id == senderUserId)
        {
            return false;
        }

        if (candidate.HasPermission(PermissionKind.IsDisabled))
        {
            return false;
        }

        if (config.ExcludeHiddenUsers && candidate.HasPermission(PermissionKind.IsHidden))
        {
            return false;
        }

        if (config.AllowUserPrivacyOverrides
            && allPrefs.TryGetValue(candidate.Id, out var pref)
            && pref.AcceptMessages == false)
        {
            return false;
        }

        return true;
    }

    private static bool ShouldSendLiveNotification(
        Guid recipientUserId,
        IReadOnlyDictionary<Guid, MessageUserPreferencesRecord> allPrefs,
        PluginConfiguration config)
    {
        if (!config.SendLiveSessionNotifications)
        {
            return false;
        }

        if (config.AllowUserPrivacyOverrides
            && allPrefs.TryGetValue(recipientUserId, out var pref)
            && pref.ReceiveLiveNotifications == false)
        {
            return false;
        }

        return true;
    }

    private bool TryGetVisibleItem(
        Guid itemId,
        User user,
        Dictionary<Guid, BaseItem?> cache,
        out BaseItem? item)
    {
        if (!cache.TryGetValue(itemId, out item))
        {
            item = _libraryManager.GetItemById<BaseItem>(itemId, user);
            cache[itemId] = item;
        }

        return item is not null;
    }

    private DirectMessageDto MapMessageDto(
        DirectMessageRecord record,
        BaseItem item,
        User currentUser,
        Dictionary<Guid, User> allUsers,
        Dictionary<Guid, MessageUserDto> userDtoCache)
    {
        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);
        return new DirectMessageDto
        {
            Id = record.Id,
            ItemId = record.ItemId,
            Item = ToItemSummary(item),
            Sender = ResolveUserDto(record.SenderUserId, allUsers, userDtoCache),
            Recipient = ResolveUserDto(record.RecipientUserId, allUsers, userDtoCache),
            Text = record.Text,
            IsSpoiler = record.IsSpoiler,
            StartPositionTicks = record.StartPositionTicks,
            CreatedAtUtc = record.CreatedAtUtc,
            ReadAtUtc = record.ReadAtUtc,
            CanDelete = record.SenderUserId == currentUser.Id
                || record.RecipientUserId == currentUser.Id
                || isAdmin
        };
    }

    private ShareLinkDto MapShareDto(
        ShareLinkRecord record,
        BaseItem item,
        User currentUser,
        Dictionary<Guid, User> allUsers,
        Dictionary<Guid, MessageUserDto> userDtoCache,
        string? requestBaseUrl)
    {
        var serverId = _applicationHost.SystemId ?? string.Empty;
        var sharePath = $"/SchildiMessage/s/{record.Code}";
        var effectiveBase = _configProvider.Current.GetNormalizedPublicBaseUrl()
            ?? (string.IsNullOrWhiteSpace(requestBaseUrl) ? null : requestBaseUrl.TrimEnd('/'));
        var publicUrl = effectiveBase is not null ? $"{effectiveBase}{sharePath}" : null;

        var appUri = string.IsNullOrEmpty(serverId)
            ? $"schildi://share/{record.Code}"
            : $"schildi://share/{record.Code}?serverId={Uri.EscapeDataString(serverId)}";

        var webPath = string.IsNullOrEmpty(serverId)
            ? $"/web/#/details?id={record.ItemId:N}"
            : $"/web/#/details?id={record.ItemId:N}&serverId={Uri.EscapeDataString(serverId)}";

        var isAdmin = currentUser.HasPermission(PermissionKind.IsAdministrator);
        return new ShareLinkDto
        {
            Code = record.Code,
            SharePath = sharePath,
            PublicUrl = publicUrl,
            AppUri = appUri,
            WebPath = webPath,
            ServerId = serverId,
            ItemId = record.ItemId,
            Item = ToItemSummary(item),
            Creator = ResolveUserDto(record.CreatorUserId, allUsers, userDtoCache),
            Text = record.Text,
            IsSpoiler = record.IsSpoiler,
            StartPositionTicks = record.StartPositionTicks,
            CreatedAtUtc = record.CreatedAtUtc,
            ExpiresAtUtc = record.ExpiresAtUtc,
            CanDelete = record.CreatorUserId == currentUser.Id || isAdmin
        };
    }

    private MessageUserDto ResolveUserDto(
        Guid userId,
        Dictionary<Guid, User> allUsers,
        Dictionary<Guid, MessageUserDto> cache)
    {
        if (cache.TryGetValue(userId, out var existing))
        {
            return existing;
        }

        MessageUserDto dto;
        if (allUsers.TryGetValue(userId, out var user))
        {
            dto = ToUserDto(user);
        }
        else
        {
            dto = new MessageUserDto
            {
                UserId = userId,
                UserName = "Unknown User"
            };
        }

        cache[userId] = dto;
        return dto;
    }

    private MessageUserDto ToUserDto(User user)
    {
        string? primaryImageTag = null;
        try
        {
            primaryImageTag = _userManager.GetUserDto(user)?.PrimaryImageTag;
        }
        catch
        {
            // Keep null avatar tag if DTO projection is unavailable in lightweight contexts.
        }

        return new MessageUserDto
        {
            UserId = user.Id,
            UserName = user.Username ?? string.Empty,
            PrimaryImageTag = primaryImageTag
        };
    }

    private static SharedItemSummaryDto ToItemSummary(BaseItem item)
    {
        var summary = new SharedItemSummaryDto
        {
            ItemId = item.Id,
            Name = item.Name ?? string.Empty,
            ItemType = item.GetBaseItemKind().ToString(),
            ProductionYear = item.ProductionYear,
            RunTimeTicks = item.RunTimeTicks
        };

        if (item is Episode episode)
        {
            summary.SeriesName = episode.SeriesName;
            summary.SeriesId = episode.SeriesId == Guid.Empty ? null : episode.SeriesId;
            summary.SeasonNumber = episode.ParentIndexNumber;
            summary.EpisodeNumber = episode.IndexNumber;
        }
        else if (item is Season season)
        {
            summary.SeriesName = season.SeriesName;
            summary.SeriesId = season.SeriesId == Guid.Empty ? null : season.SeriesId;
            summary.SeasonNumber = season.IndexNumber;
        }

        return summary;
    }

    private static bool TryNormalizeOptionalText(
        string? rawText,
        int maxLength,
        out string? normalized,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(rawText))
        {
            normalized = null;
            return true;
        }

        var trimmed = rawText.Trim();
        if (trimmed.Length > maxLength)
        {
            normalized = null;
            error = $"Message text must not exceed {maxLength} characters.";
            return false;
        }

        normalized = trimmed;
        return true;
    }

    private static bool TryNormalizeStartPositionTicks(
        long? rawTicks,
        BaseItem item,
        out long? normalized,
        out string? error)
    {
        error = null;
        if (!rawTicks.HasValue || rawTicks.Value == 0)
        {
            normalized = null;
            return true;
        }

        if (rawTicks.Value < 0)
        {
            normalized = null;
            error = "StartPositionTicks must not be negative.";
            return false;
        }

        if (item.RunTimeTicks is > 0 && rawTicks.Value > item.RunTimeTicks.Value)
        {
            normalized = item.RunTimeTicks.Value;
            return true;
        }

        normalized = rawTicks.Value;
        return true;
    }

    private static string GenerateShareCode()
    {
        Span<char> buffer = stackalloc char[ShareCodeLength];
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] = ShareCodeAlphabet[RandomNumberGenerator.GetInt32(ShareCodeAlphabet.Length)];
        }

        return new string(buffer);
    }
}
