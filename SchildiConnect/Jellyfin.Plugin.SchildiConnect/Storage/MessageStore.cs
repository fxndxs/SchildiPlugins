namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>Persistence for direct messages, share links, and user connect preferences.</summary>
public interface IMessageStore
{
    /// <summary>Adds direct message records.</summary>
    Task AddMessagesAsync(IReadOnlyList<DirectMessageRecord> records, CancellationToken ct);

    /// <summary>Gets all non-deleted inbox messages for a recipient ordered newest first.</summary>
    Task<IReadOnlyList<DirectMessageRecord>> GetInboxAsync(Guid recipientUserId, CancellationToken ct);

    /// <summary>Gets all non-deleted sent messages for a sender ordered newest first.</summary>
    Task<IReadOnlyList<DirectMessageRecord>> GetSentAsync(Guid senderUserId, CancellationToken ct);

    /// <summary>Gets a single message by ID.</summary>
    Task<DirectMessageRecord?> GetMessageAsync(Guid messageId, CancellationToken ct);

    /// <summary>Marks a single inbox message as read.</summary>
    Task<DirectMessageRecord?> MarkReadAsync(Guid messageId, Guid recipientUserId, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Marks all unread inbox messages for a user as read.</summary>
    Task<int> MarkAllReadAsync(Guid recipientUserId, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Records a recipient reaction/reply on a message.</summary>
    Task<DirectMessageRecord?> SetReactionAsync(Guid messageId, Guid recipientUserId, string kind, string? note, DateTimeOffset nowUtc, CancellationToken ct);

    /// <summary>Soft-deletes a message for sender or recipient (and purges when both deleted).</summary>
    Task<bool> DeleteMessageAsync(Guid messageId, Guid callerUserId, bool isAdmin, CancellationToken ct);

    /// <summary>Adds a new share link.</summary>
    Task AddShareAsync(ShareLinkRecord record, CancellationToken ct);

    /// <summary>Gets a share link by code.</summary>
    Task<ShareLinkRecord?> GetShareAsync(string code, CancellationToken ct);

    /// <summary>Gets all share links created by a user.</summary>
    Task<IReadOnlyList<ShareLinkRecord>> GetSharesByCreatorAsync(Guid creatorUserId, CancellationToken ct);

    /// <summary>Revokes a share link.</summary>
    Task<bool> DeleteShareAsync(string code, Guid callerUserId, bool isAdmin, CancellationToken ct);

    /// <summary>Gets user preferences overrides.</summary>
    Task<UserConnectPreferencesRecord?> GetPreferencesAsync(Guid userId, CancellationToken ct);

    /// <summary>Saves user preferences overrides.</summary>
    Task SavePreferencesAsync(UserConnectPreferencesRecord record, CancellationToken ct);

    /// <summary>Prunes expired shares and old messages.</summary>
    Task<int> PruneAsync(DateTimeOffset nowUtc, TimeSpan messageRetention, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IMessageStore"/>.</summary>
public sealed class JsonMessageStore : IMessageStore, IDisposable
{
    private readonly AtomicJsonFile<MessageFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonMessageStore"/>.</summary>
    public JsonMessageStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<MessageFileState>(pathProvider, "messages.json");
    }

    /// <inheritdoc />
    public Task AddMessagesAsync(IReadOnlyList<DirectMessageRecord> records, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Messages.AddRange(records);
            return (records.Count, records.Count > 0);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<DirectMessageRecord>> GetInboxAsync(Guid recipientUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<DirectMessageRecord>>(s =>
            s.Messages
                .Where(m => m.RecipientUserId == recipientUserId && !m.DeletedByRecipient)
                .OrderByDescending(m => m.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<DirectMessageRecord>> GetSentAsync(Guid senderUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<DirectMessageRecord>>(s =>
            s.Messages
                .Where(m => m.SenderUserId == senderUserId && !m.DeletedBySender)
                .OrderByDescending(m => m.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<DirectMessageRecord?> GetMessageAsync(Guid messageId, CancellationToken ct) =>
        _file.ReadAsync(s => s.Messages.FirstOrDefault(m => m.Id == messageId), ct);

    /// <inheritdoc />
    public Task<DirectMessageRecord?> MarkReadAsync(Guid messageId, Guid recipientUserId, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var msg = s.Messages.FirstOrDefault(m => m.Id == messageId && m.RecipientUserId == recipientUserId && !m.DeletedByRecipient);
            if (msg is null)
            {
                return ((DirectMessageRecord?)null, false);
            }

            if (msg.ReadAtUtc is null)
            {
                msg.ReadAtUtc = nowUtc;
                return (msg, true);
            }

            return (msg, false);
        }, ct);

    /// <inheritdoc />
    public Task<int> MarkAllReadAsync(Guid recipientUserId, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var count = 0;
            foreach (var msg in s.Messages)
            {
                if (msg.RecipientUserId == recipientUserId && !msg.DeletedByRecipient && msg.ReadAtUtc is null)
                {
                    msg.ReadAtUtc = nowUtc;
                    count++;
                }
            }

            return (count, count > 0);
        }, ct);

    /// <inheritdoc />
    public Task<DirectMessageRecord?> SetReactionAsync(Guid messageId, Guid recipientUserId, string kind, string? note, DateTimeOffset nowUtc, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var msg = s.Messages.FirstOrDefault(m => m.Id == messageId && m.RecipientUserId == recipientUserId && !m.DeletedByRecipient);
            if (msg is null)
            {
                return ((DirectMessageRecord?)null, false);
            }

            msg.ReactionKind = kind;
            msg.ReactionNote = note;
            msg.ReactionUpdatedAtUtc = nowUtc;
            msg.ReadAtUtc ??= nowUtc;
            return (msg, true);
        }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteMessageAsync(Guid messageId, Guid callerUserId, bool isAdmin, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var msg = s.Messages.FirstOrDefault(m => m.Id == messageId);
            if (msg is null)
            {
                return (false, false);
            }

            if (isAdmin)
            {
                s.Messages.Remove(msg);
                return (true, true);
            }

            var changed = false;
            if (msg.RecipientUserId == callerUserId && !msg.DeletedByRecipient)
            {
                msg.DeletedByRecipient = true;
                changed = true;
            }

            if (msg.SenderUserId == callerUserId && !msg.DeletedBySender)
            {
                msg.DeletedBySender = true;
                changed = true;
            }

            if (msg.DeletedByRecipient && msg.DeletedBySender)
            {
                s.Messages.Remove(msg);
            }

            return (changed, changed);
        }, ct);

    /// <inheritdoc />
    public Task AddShareAsync(ShareLinkRecord record, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Shares.Add(record);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<ShareLinkRecord?> GetShareAsync(string code, CancellationToken ct) =>
        _file.ReadAsync(s => s.Shares.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal)), ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<ShareLinkRecord>> GetSharesByCreatorAsync(Guid creatorUserId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<ShareLinkRecord>>(s =>
            s.Shares
                .Where(x => x.CreatorUserId == creatorUserId)
                .OrderByDescending(x => x.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<bool> DeleteShareAsync(string code, Guid callerUserId, bool isAdmin, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var share = s.Shares.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal));
            if (share is null || (!isAdmin && share.CreatorUserId != callerUserId))
            {
                return (false, false);
            }

            s.Shares.Remove(share);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<UserConnectPreferencesRecord?> GetPreferencesAsync(Guid userId, CancellationToken ct) =>
        _file.ReadAsync(s => s.Preferences.FirstOrDefault(p => p.UserId == userId), ct);

    /// <inheritdoc />
    public Task SavePreferencesAsync(UserConnectPreferencesRecord record, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Preferences.RemoveAll(p => p.UserId == record.UserId);
            s.Preferences.Add(record);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<int> PruneAsync(DateTimeOffset nowUtc, TimeSpan messageRetention, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var cutoff = nowUtc - messageRetention;
            var removedShares = s.Shares.RemoveAll(x => x.ExpiresAtUtc.HasValue && x.ExpiresAtUtc.Value <= nowUtc);
            var removedMsgs = s.Messages.RemoveAll(m => m.CreatedAtUtc < cutoff);
            var total = removedShares + removedMsgs;
            return (total, total > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class MessageFileState
    {
        public List<DirectMessageRecord> Messages { get; set; } = [];
        public List<ShareLinkRecord> Shares { get; set; } = [];
        public List<UserConnectPreferencesRecord> Preferences { get; set; } = [];
    }
}
