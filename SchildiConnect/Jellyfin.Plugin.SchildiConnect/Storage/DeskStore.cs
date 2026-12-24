namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>Persistence for playback issue reports, lightweight media requests, and admin announcements.</summary>
public interface IDeskStore
{
    /// <summary>Adds an issue report.</summary>
    Task AddIssueAsync(IssueReportRecord issue, CancellationToken ct);

    /// <summary>Gets issue reports (all for admin, or only caller's own).</summary>
    Task<IReadOnlyList<IssueReportRecord>> GetIssuesAsync(Guid? reporterUserId, CancellationToken ct);

    /// <summary>Updates an issue ticket.</summary>
    Task<IssueReportRecord?> UpdateIssueAsync(Guid issueId, string status, string? adminNote, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Adds a media request.</summary>
    Task AddRequestAsync(MediaRequestRecord request, CancellationToken ct);

    /// <summary>Gets media requests (all or filtered by requester).</summary>
    Task<IReadOnlyList<MediaRequestRecord>> GetRequestsAsync(Guid? requesterUserId, CancellationToken ct);

    /// <summary>Updates a media request.</summary>
    Task<MediaRequestRecord?> UpdateRequestAsync(Guid requestId, string status, string? adminNote, Guid? fulfilledItemId, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Removes a media request; with a requester only if it is theirs.</summary>
    Task<bool> DeleteRequestAsync(Guid requestId, Guid? requesterUserId, CancellationToken ct);

    /// <summary>Finds open/approved media requests matching a newly added item and marks them Available.</summary>
    Task<IReadOnlyList<MediaRequestRecord>> FulfillMatchingRequestsAsync(
        string? tmdbId,
        string itemName,
        int? year,
        string mediaType,
        Guid itemId,
        DateTimeOffset nowUtc,
        CancellationToken ct);

    /// <summary>Puts requests fulfilled by this item back to Approved.</summary>
    Task<int> ReopenFulfilledAsync(Guid itemId, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Adds an admin announcement.</summary>
    Task AddAnnouncementAsync(AnnouncementRecord announcement, CancellationToken ct);

    /// <summary>Gets active (non-expired) announcements.</summary>
    Task<IReadOnlyList<AnnouncementRecord>> GetActiveAnnouncementsAsync(DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Marks an announcement dismissed for a user.</summary>
    Task<bool> DismissAnnouncementAsync(Guid announcementId, Guid userId, CancellationToken ct);

    /// <summary>Deletes an announcement.</summary>
    Task<bool> DeleteAnnouncementAsync(Guid announcementId, CancellationToken ct);

    /// <summary>Prunes expired announcements.</summary>
    Task<int> PruneAsync(DateTimeOffset nowUtc, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IDeskStore"/>.</summary>
public sealed class JsonDeskStore : IDeskStore, IDisposable
{
    private readonly AtomicJsonFile<DeskFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonDeskStore"/>.</summary>
    public JsonDeskStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<DeskFileState>(pathProvider, "desk.json");
    }

    /// <inheritdoc />
    public Task AddIssueAsync(IssueReportRecord issue, CancellationToken ct) =>
        _file.UpdateAsync(s => { s.Issues.Add(issue); return (true, true); }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<IssueReportRecord>> GetIssuesAsync(Guid? reporterUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<IssueReportRecord>>(s =>
            s.Issues
                .Where(i => !reporterUserId.HasValue || i.ReporterUserId == reporterUserId.Value)
                .OrderByDescending(i => i.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<IssueReportRecord?> UpdateIssueAsync(Guid issueId, string status, string? adminNote, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var issue = s.Issues.FirstOrDefault(i => i.Id == issueId);
            if (issue is null)
            {
                return ((IssueReportRecord?)null, false);
            }

            issue.Status = status;
            issue.AdminNote = adminNote;
            issue.UpdatedAtUtc = nowUtc;
            return (issue, true);
        }, ct);

    /// <inheritdoc />
    public Task AddRequestAsync(MediaRequestRecord request, CancellationToken ct) =>
        _file.UpdateAsync(s => { s.Requests.Add(request); return (true, true); }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<MediaRequestRecord>> GetRequestsAsync(Guid? requesterUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<MediaRequestRecord>>(s =>
            s.Requests
                .Where(r => !requesterUserId.HasValue || r.RequesterUserId == requesterUserId.Value)
                .OrderByDescending(r => r.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<MediaRequestRecord?> UpdateRequestAsync(Guid requestId, string status, string? adminNote, Guid? fulfilledItemId, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var req = s.Requests.FirstOrDefault(r => r.Id == requestId);
            if (req is null)
            {
                return ((MediaRequestRecord?)null, false);
            }

            req.Status = status;
            req.AdminNote = adminNote;
            if (fulfilledItemId.HasValue)
            {
                req.FulfilledItemId = fulfilledItemId;
            }

            req.UpdatedAtUtc = nowUtc;
            return (req, true);
        }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteRequestAsync(Guid requestId, Guid? requesterUserId, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Requests.RemoveAll(r => r.Id == requestId
                && (!requesterUserId.HasValue || r.RequesterUserId == requesterUserId.Value));
            return (removed > 0, removed > 0);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<MediaRequestRecord>> FulfillMatchingRequestsAsync(
        string? tmdbId,
        string itemName,
        int? year,
        string mediaType,
        Guid itemId,
        DateTimeOffset nowUtc,
        CancellationToken ct) =>
        _file.UpdateAsync<IReadOnlyList<MediaRequestRecord>>(s =>
        {
            var fulfilled = new List<MediaRequestRecord>();
            foreach (var req in s.Requests)
            {
                if (req.Status is not ("Pending" or "Approved"))
                {
                    continue;
                }

                if (!string.Equals(req.MediaType, mediaType, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var matchedByTmdb = !string.IsNullOrWhiteSpace(tmdbId)
                    && !string.IsNullOrWhiteSpace(req.TmdbId)
                    && string.Equals(req.TmdbId.Trim(), tmdbId.Trim(), StringComparison.OrdinalIgnoreCase);

                var matchedByTitle = string.Equals(req.Title.Trim(), itemName.Trim(), StringComparison.OrdinalIgnoreCase)
                    && (!req.Year.HasValue || !year.HasValue || req.Year.Value == year.Value);

                if (matchedByTmdb || matchedByTitle)
                {
                    req.Status = "Available";
                    req.FulfilledItemId = itemId;
                    req.UpdatedAtUtc = nowUtc;
                    fulfilled.Add(req);
                }
            }

            return (fulfilled, fulfilled.Count > 0);
        }, ct);

    /// <inheritdoc />
    public Task<int> ReopenFulfilledAsync(Guid itemId, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var reopened = s.Requests.Where(r => r.Status == "Available" && r.FulfilledItemId == itemId).ToList();
            foreach (var req in reopened)
            {
                req.Status = "Approved";
                req.FulfilledItemId = null;
                req.UpdatedAtUtc = nowUtc;
            }

            return (reopened.Count, reopened.Count > 0);
        }, ct);

    /// <inheritdoc />
    public Task AddAnnouncementAsync(AnnouncementRecord announcement, CancellationToken ct) =>
        _file.UpdateAsync(s => { s.Announcements.Add(announcement); return (true, true); }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<AnnouncementRecord>> GetActiveAnnouncementsAsync(DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<AnnouncementRecord>>(s =>
            s.Announcements
                .Where(a => !a.ExpiresAtUtc.HasValue || a.ExpiresAtUtc.Value > nowUtc)
                .OrderByDescending(a => a.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<bool> DismissAnnouncementAsync(Guid announcementId, Guid userId, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var ann = s.Announcements.FirstOrDefault(a => a.Id == announcementId);
            if (ann is null)
            {
                return (false, false);
            }

            if (!ann.DismissedByUserIds.Contains(userId))
            {
                ann.DismissedByUserIds.Add(userId);
                return (true, true);
            }

            return (true, false);
        }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteAnnouncementAsync(Guid announcementId, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Announcements.RemoveAll(a => a.Id == announcementId);
            return (removed > 0, removed > 0);
        }, ct);

    /// <inheritdoc />
    public Task<int> PruneAsync(DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Announcements.RemoveAll(a => a.ExpiresAtUtc.HasValue && a.ExpiresAtUtc.Value <= nowUtc);
            return (removed, removed > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class DeskFileState
    {
        public List<IssueReportRecord> Issues { get; set; } = [];
        public List<MediaRequestRecord> Requests { get; set; } = [];
        public List<AnnouncementRecord> Announcements { get; set; } = [];
    }
}
