using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>Handles playback/file issue reports, lightweight media requests, and admin server announcements.</summary>
public interface IDeskService
{
    /// <summary>Creates a playback/file issue report enriched with server metadata.</summary>
    Task<ConnectOperationResult<IssueReportDto>> CreateIssueAsync(User reporter, CreateIssueReportRequest request, CancellationToken ct);

    /// <summary>Lists issue reports (all for admins, own for regular users).</summary>
    Task<ConnectOperationResult<IReadOnlyList<IssueReportDto>>> GetIssuesAsync(User user, CancellationToken ct);

    /// <summary>Updates an issue ticket status and sends an optional reply to the reporter (admin only).</summary>
    Task<ConnectOperationResult<IssueReportDto>> UpdateIssueAsync(User admin, Guid issueId, UpdateIssueReportRequest request, CancellationToken ct);

    /// <summary>Creates a lightweight media request.</summary>
    Task<ConnectOperationResult<MediaRequestDto>> CreateMediaRequestAsync(User requester, CreateMediaRequestRequest request, CancellationToken ct);

    /// <summary>Lists media requests (all for admins, own for regular users).</summary>
    Task<ConnectOperationResult<IReadOnlyList<MediaRequestDto>>> GetMediaRequestsAsync(User user, CancellationToken ct);

    /// <summary>Updates a media request (admin only).</summary>
    Task<ConnectOperationResult<MediaRequestDto>> UpdateMediaRequestAsync(User admin, Guid requestId, UpdateMediaRequestRequest request, CancellationToken ct);

    /// <summary>Withdraws a media request: users their own, admins any.</summary>
    Task<ConnectOperationResult<bool>> DeleteMediaRequestAsync(User user, Guid requestId, CancellationToken ct);

    /// <summary>Auto-fulfills matching media requests when a new item is added to Jellyfin.</summary>
    Task OnItemAddedAsync(BaseItem item, CancellationToken ct);

    /// <summary>Gets active server announcements for the caller.</summary>
    Task<ConnectOperationResult<IReadOnlyList<ServerAnnouncementDto>>> GetAnnouncementsAsync(User user, bool includeDismissed, CancellationToken ct);

    /// <summary>Creates a new server announcement (admin only).</summary>
    Task<ConnectOperationResult<ServerAnnouncementDto>> CreateAnnouncementAsync(User admin, CreateAnnouncementRequest request, CancellationToken ct);

    /// <summary>Dismisses an announcement for the calling user.</summary>
    Task<ConnectOperationResult<bool>> DismissAnnouncementAsync(User user, Guid announcementId, CancellationToken ct);

    /// <summary>Deletes an announcement (admin only).</summary>
    Task<ConnectOperationResult<bool>> DeleteAnnouncementAsync(User admin, Guid announcementId, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IDeskService"/>.</summary>
public sealed class DeskService : IDeskService
{
    private static readonly HashSet<string> ValidIssueCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "Audio", "Subtitles", "Video", "WrongMatch", "BrokenFile", "Other"
    };

    private static readonly HashSet<string> ValidIssueStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Open", "InProgress", "Resolved", "Dismissed"
    };

    private static readonly HashSet<string> ValidRequestStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Pending", "Approved", "Available", "Declined"
    };

    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IDeskStore _store;
    private readonly IConnectConfigurationProvider _config;
    private readonly ILiveNotificationDispatcher _notifications;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="DeskService"/>.</summary>
    public DeskService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IDeskStore store,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications)
        : this(userManager, libraryManager, store, config, notifications, TimeProvider.System)
    {
    }

    internal DeskService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IDeskStore store,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications,
        TimeProvider time)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _store = store;
        _config = config;
        _notifications = notifications;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IssueReportDto>> CreateIssueAsync(User reporter, CreateIssueReportRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableIssueReports)
        {
            return ConnectOperationResult<IssueReportDto>.Forbidden("Issue reporting is disabled.");
        }

        var item = ConnectHelper.GetAccessibleItem(_libraryManager, request.ItemId, reporter);
        if (item is null)
        {
            return ConnectOperationResult<IssueReportDto>.NotFound("Item not found or not accessible.");
        }

        var description = ConnectHelper.NormalizeOptionalText(request.Description, cfg.GetEffectiveMaxMessageLength());
        if (string.IsNullOrEmpty(description))
        {
            return ConnectOperationResult<IssueReportDto>.BadRequest("Description is required.");
        }

        var category = ValidIssueCategories.Contains(request.Category ?? string.Empty)
            ? request.Category!.Trim()
            : "Other";

        var now = _time.GetUtcNow();
        var record = new IssueReportRecord
        {
            Id = Guid.NewGuid(),
            ItemId = item.Id,
            ReporterUserId = reporter.Id,
            Category = category,
            Description = description,
            Status = "Open",
            PositionTicks = request.PositionTicks is > 0 ? request.PositionTicks : null,
            AudioTrack = ConnectHelper.NormalizeOptionalText(request.AudioTrack, 120),
            SubtitleTrack = ConnectHelper.NormalizeOptionalText(request.SubtitleTrack, 120),
            PlayMethod = ConnectHelper.NormalizeOptionalText(request.PlayMethod, 40),
            ClientInfo = ConnectHelper.NormalizeOptionalText(request.ClientInfo, 120),
            ServerFileName = string.IsNullOrEmpty(item.Path) ? null : Path.GetFileName(item.Path),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await _store.AddIssueAsync(record, ct).ConfigureAwait(false);

        if (cfg.EnableLiveNotifications)
        {
            foreach (var admin in _userManager.GetUsers().Where(u => u.Id != reporter.Id && ConnectHelper.IsAdmin(u)))
            {
                await _notifications.NotifyUserAsync(
                    admin.Id,
                    reporter.Id,
                    $"Dateiproblem gemeldet ({category})",
                    $"{reporter.Username} zu „{item.Name}“: {description}",
                    new Dictionary<string, string>
                    {
                        ["SchildiConnectKind"] = "IssueReported",
                        ["SchildiItemId"] = item.Id.ToString("N")
                    },
                    ct).ConfigureAwait(false);
            }
        }

        return ConnectOperationResult<IssueReportDto>.Ok(MapIssue(record, reporter, item));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IReadOnlyList<IssueReportDto>>> GetIssuesAsync(User user, CancellationToken ct)
    {
        if (!_config.Current.EnableIssueReports)
        {
            return ConnectOperationResult<IReadOnlyList<IssueReportDto>>.Forbidden("Issue reporting is disabled.");
        }

        var isAdmin = ConnectHelper.IsAdmin(user);
        var records = await _store.GetIssuesAsync(isAdmin ? null : user.Id, ct).ConfigureAwait(false);
        return ConnectOperationResult<IReadOnlyList<IssueReportDto>>.Ok(
            records.Select(r => MapIssue(r, user, ConnectHelper.GetAccessibleItem(_libraryManager, r.ItemId, user))).ToList());
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IssueReportDto>> UpdateIssueAsync(User admin, Guid issueId, UpdateIssueReportRequest request, CancellationToken ct)
    {
        if (!ConnectHelper.IsAdmin(admin))
        {
            return ConnectOperationResult<IssueReportDto>.Forbidden("Administrator permission required.");
        }

        var status = ValidIssueStatuses.Contains(request.Status ?? string.Empty) ? request.Status!.Trim() : "Resolved";
        var note = ConnectHelper.NormalizeOptionalText(request.AdminNote, _config.Current.GetEffectiveMaxMessageLength());
        var updated = await _store.UpdateIssueAsync(issueId, status, note, _time.GetUtcNow(), ct).ConfigureAwait(false);
        if (updated is null)
        {
            return ConnectOperationResult<IssueReportDto>.NotFound("Issue ticket not found.");
        }

        var item = ConnectHelper.GetAccessibleItem(_libraryManager, updated.ItemId, admin);
        if (_config.Current.EnableLiveNotifications && updated.ReporterUserId != admin.Id)
        {
            var body = string.IsNullOrEmpty(note)
                ? $"Status für „{item?.Name ?? "Titel"}“: {status}"
                : $"„{item?.Name ?? "Titel"}“ ({status}): {note}";
            await _notifications.NotifyUserAsync(
                updated.ReporterUserId,
                admin.Id,
                "Update zu deiner Problem-Meldung",
                body,
                new Dictionary<string, string>
                {
                    ["SchildiConnectKind"] = "IssueUpdated",
                    ["SchildiItemId"] = updated.ItemId.ToString("N")
                },
                ct).ConfigureAwait(false);
        }

        return ConnectOperationResult<IssueReportDto>.Ok(MapIssue(updated, admin, item));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<MediaRequestDto>> CreateMediaRequestAsync(User requester, CreateMediaRequestRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableMediaRequests)
        {
            return ConnectOperationResult<MediaRequestDto>.Forbidden("Media requests are disabled.");
        }

        var title = ConnectHelper.NormalizeOptionalText(request.Title, 200);
        if (string.IsNullOrEmpty(title))
        {
            return ConnectOperationResult<MediaRequestDto>.BadRequest("Title is required.");
        }

        var now = _time.GetUtcNow();
        var record = new MediaRequestRecord
        {
            Id = Guid.NewGuid(),
            RequesterUserId = requester.Id,
            Title = title,
            MediaType = string.IsNullOrWhiteSpace(request.MediaType) ? "Movie" : request.MediaType.Trim(),
            Year = request.Year,
            TmdbId = ConnectHelper.NormalizeOptionalText(request.TmdbId, 40),
            Note = ConnectHelper.NormalizeOptionalText(request.Note, cfg.GetEffectiveMaxMessageLength()),
            Status = "Pending",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await _store.AddRequestAsync(record, ct).ConfigureAwait(false);
        return ConnectOperationResult<MediaRequestDto>.Ok(MapRequest(record));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IReadOnlyList<MediaRequestDto>>> GetMediaRequestsAsync(User user, CancellationToken ct)
    {
        if (!_config.Current.EnableMediaRequests)
        {
            return ConnectOperationResult<IReadOnlyList<MediaRequestDto>>.Forbidden("Media requests are disabled.");
        }

        var isAdmin = ConnectHelper.IsAdmin(user);
        var records = await _store.GetRequestsAsync(isAdmin ? null : user.Id, ct).ConfigureAwait(false);
        return ConnectOperationResult<IReadOnlyList<MediaRequestDto>>.Ok(records.Select(MapRequest).ToList());
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<MediaRequestDto>> UpdateMediaRequestAsync(User admin, Guid requestId, UpdateMediaRequestRequest request, CancellationToken ct)
    {
        if (!ConnectHelper.IsAdmin(admin))
        {
            return ConnectOperationResult<MediaRequestDto>.Forbidden("Administrator permission required.");
        }

        var status = ValidRequestStatuses.Contains(request.Status ?? string.Empty) ? request.Status!.Trim() : "Approved";
        var note = ConnectHelper.NormalizeOptionalText(request.AdminNote, _config.Current.GetEffectiveMaxMessageLength());
        var updated = await _store.UpdateRequestAsync(requestId, status, note, request.FulfilledItemId, _time.GetUtcNow(), ct).ConfigureAwait(false);
        if (updated is null)
        {
            return ConnectOperationResult<MediaRequestDto>.NotFound("Media request not found.");
        }

        if (_config.Current.EnableLiveNotifications && updated.RequesterUserId != admin.Id)
        {
            await _notifications.NotifyUserAsync(
                updated.RequesterUserId,
                admin.Id,
                $"Wunsch-Update: {updated.Title}",
                string.IsNullOrEmpty(note) ? $"Neuer Status: {status}" : $"{status}: {note}",
                new Dictionary<string, string> { ["SchildiConnectKind"] = "RequestUpdated" },
                ct).ConfigureAwait(false);
        }

        return ConnectOperationResult<MediaRequestDto>.Ok(MapRequest(updated));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<bool>> DeleteMediaRequestAsync(User user, Guid requestId, CancellationToken ct)
    {
        // Someone else's request reads as "not found" – no hint that it exists.
        var ok = await _store.DeleteRequestAsync(requestId, ConnectHelper.IsAdmin(user) ? null : user.Id, ct).ConfigureAwait(false);
        return ok ? ConnectOperationResult<bool>.Ok(true) : ConnectOperationResult<bool>.NotFound("Media request not found.");
    }

    /// <inheritdoc />
    public async Task OnItemAddedAsync(BaseItem item, CancellationToken ct)
    {
        if (!_config.Current.EnableMediaRequests || string.IsNullOrWhiteSpace(item.Name))
        {
            return;
        }

        var kind = item.GetBaseItemKind();
        var mediaType = kind switch
        {
            BaseItemKind.Movie => "Movie",
            BaseItemKind.Series => "Series",
            BaseItemKind.MusicAlbum or BaseItemKind.Audio => "Music",
            BaseItemKind.Book or BaseItemKind.AudioBook => "Book",
            _ => null
        };

        if (mediaType is null)
        {
            return;
        }

        item.ProviderIds.TryGetValue("Tmdb", out var tmdbId);
        var fulfilled = await _store.FulfillMatchingRequestsAsync(
            tmdbId, item.Name, item.ProductionYear, mediaType, item.Id, _time.GetUtcNow(), ct).ConfigureAwait(false);

        if (_config.Current.EnableLiveNotifications)
        {
            foreach (var req in fulfilled)
            {
                await _notifications.NotifyUserAsync(
                    req.RequesterUserId,
                    req.RequesterUserId,
                    "Dein Wunsch ist verfügbar!",
                    $"„{item.Name}“ wurde soeben zur Mediathek hinzugefügt.",
                    new Dictionary<string, string>
                    {
                        ["SchildiConnectKind"] = "RequestFulfilled",
                        ["SchildiItemId"] = item.Id.ToString("N")
                    },
                    ct).ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IReadOnlyList<ServerAnnouncementDto>>> GetAnnouncementsAsync(User user, bool includeDismissed, CancellationToken ct)
    {
        if (!_config.Current.EnableAnnouncements)
        {
            return ConnectOperationResult<IReadOnlyList<ServerAnnouncementDto>>.Forbidden("Announcements are disabled.");
        }

        var active = await _store.GetActiveAnnouncementsAsync(_time.GetUtcNow(), ct).ConfigureAwait(false);
        var list = active
            .Where(a => includeDismissed || !a.DismissedByUserIds.Contains(user.Id))
            .Select(a => MapAnnouncement(a, user.Id))
            .ToList();

        return ConnectOperationResult<IReadOnlyList<ServerAnnouncementDto>>.Ok(list);
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<ServerAnnouncementDto>> CreateAnnouncementAsync(User admin, CreateAnnouncementRequest request, CancellationToken ct)
    {
        if (!_config.Current.EnableAnnouncements)
        {
            return ConnectOperationResult<ServerAnnouncementDto>.Forbidden("Announcements are disabled.");
        }

        if (!ConnectHelper.IsAdmin(admin))
        {
            return ConnectOperationResult<ServerAnnouncementDto>.Forbidden("Administrator permission required.");
        }

        var title = ConnectHelper.NormalizeOptionalText(request.Title, 140);
        var body = ConnectHelper.NormalizeOptionalText(request.Body, _config.Current.GetEffectiveMaxMessageLength());
        if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(body))
        {
            return ConnectOperationResult<ServerAnnouncementDto>.BadRequest("Title and body are required.");
        }

        var now = _time.GetUtcNow();
        var hours = request.ExpiresInHours is > 0 ? Math.Clamp(request.ExpiresInHours.Value, 1, 24 * 90) : 24 * 7;
        var severity = request.Severity is "Maintenance" or "New" ? request.Severity : "Info";
        var record = new AnnouncementRecord
        {
            Id = Guid.NewGuid(),
            AuthorUserId = admin.Id,
            Title = title,
            Body = body,
            Severity = severity,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddHours(hours)
        };

        await _store.AddAnnouncementAsync(record, ct).ConfigureAwait(false);
        return ConnectOperationResult<ServerAnnouncementDto>.Ok(MapAnnouncement(record, admin.Id));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<bool>> DismissAnnouncementAsync(User user, Guid announcementId, CancellationToken ct)
    {
        var ok = await _store.DismissAnnouncementAsync(announcementId, user.Id, ct).ConfigureAwait(false);
        return ok ? ConnectOperationResult<bool>.Ok(true) : ConnectOperationResult<bool>.NotFound("Announcement not found.");
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<bool>> DeleteAnnouncementAsync(User admin, Guid announcementId, CancellationToken ct)
    {
        if (!ConnectHelper.IsAdmin(admin))
        {
            return ConnectOperationResult<bool>.Forbidden("Administrator permission required.");
        }

        var ok = await _store.DeleteAnnouncementAsync(announcementId, ct).ConfigureAwait(false);
        return ok ? ConnectOperationResult<bool>.Ok(true) : ConnectOperationResult<bool>.NotFound("Announcement not found.");
    }

    private IssueReportDto MapIssue(IssueReportRecord r, User viewer, BaseItem? item) => new()
    {
        Id = r.Id,
        ItemId = r.ItemId,
        Item = ConnectHelper.ToItemSummary(item, r.ItemId),
        Reporter = ConnectHelper.ToUserDto(_userManager.GetUserById(r.ReporterUserId), r.ReporterUserId),
        Category = r.Category,
        Description = r.Description,
        Status = r.Status,
        AdminNote = r.AdminNote,
        PositionTicks = r.PositionTicks,
        AudioTrack = r.AudioTrack,
        SubtitleTrack = r.SubtitleTrack,
        PlayMethod = r.PlayMethod,
        ClientInfo = r.ClientInfo,
        ServerFileName = ConnectHelper.IsAdmin(viewer) ? r.ServerFileName : null,
        CreatedAtUtc = r.CreatedAtUtc,
        UpdatedAtUtc = r.UpdatedAtUtc
    };

    private MediaRequestDto MapRequest(MediaRequestRecord r) => new()
    {
        Id = r.Id,
        Requester = ConnectHelper.ToUserDto(_userManager.GetUserById(r.RequesterUserId), r.RequesterUserId),
        Title = r.Title,
        MediaType = r.MediaType,
        Year = r.Year,
        TmdbId = r.TmdbId,
        Note = r.Note,
        Status = r.Status,
        AdminNote = r.AdminNote,
        FulfilledItemId = r.FulfilledItemId,
        CreatedAtUtc = r.CreatedAtUtc,
        UpdatedAtUtc = r.UpdatedAtUtc
    };

    private ServerAnnouncementDto MapAnnouncement(AnnouncementRecord r, Guid viewerId) => new()
    {
        Id = r.Id,
        Title = r.Title,
        Body = r.Body,
        Severity = r.Severity,
        Author = ConnectHelper.ToUserDto(_userManager.GetUserById(r.AuthorUserId), r.AuthorUserId),
        CreatedAtUtc = r.CreatedAtUtc,
        ExpiresAtUtc = r.ExpiresAtUtc,
        IsDismissed = r.DismissedByUserIds.Contains(viewerId)
    };
}
