namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>Persistence for movie-night voting sessions and match-finder swipes.</summary>
public interface IVoteStore
{
    /// <summary>Adds a new voting session.</summary>
    Task AddSessionAsync(VoteSessionRecord session, CancellationToken ct);

    /// <summary>Gets a session by short code.</summary>
    Task<VoteSessionRecord?> GetSessionAsync(string code, CancellationToken ct);

    /// <summary>Gets sessions visible to a user ordered newest first.</summary>
    Task<IReadOnlyList<VoteSessionRecord>> GetSessionsForUserAsync(Guid userId, CancellationToken ct);

    /// <summary>Updates a session atomically.</summary>
    Task<VoteSessionRecord?> MutateSessionAsync(string code, Func<VoteSessionRecord, bool> mutator, CancellationToken ct);

    /// <summary>Deletes a session.</summary>
    Task<bool> DeleteSessionAsync(string code, CancellationToken ct);

    /// <summary>Records or updates a user swipe for the asynchronous match-finder.</summary>
    Task UpsertSwipeAsync(MatchSwipeRecord swipe, CancellationToken ct);

    /// <summary>Gets positive swipes for the given user IDs.</summary>
    Task<IReadOnlyList<MatchSwipeRecord>> GetPositiveSwipesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>Prunes old closed voting sessions.</summary>
    Task<int> PruneAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct);
}

/// <summary>JSON-backed implementation of <see cref="IVoteStore"/>.</summary>
public sealed class JsonVoteStore : IVoteStore, IDisposable
{
    private readonly AtomicJsonFile<VoteFileState> _file;

    /// <summary>Initializes a new instance of <see cref="JsonVoteStore"/>.</summary>
    public JsonVoteStore(IPluginDataPathProvider pathProvider)
    {
        _file = new AtomicJsonFile<VoteFileState>(pathProvider, "votes.json");
    }

    /// <inheritdoc />
    public Task AddSessionAsync(VoteSessionRecord session, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Sessions.Add(session);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<VoteSessionRecord?> GetSessionAsync(string code, CancellationToken ct) =>
        _file.ReadAsync(s => s.Sessions.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal)), ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<VoteSessionRecord>> GetSessionsForUserAsync(Guid userId, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<VoteSessionRecord>>(s =>
            s.Sessions
                .Where(x => x.HostUserId == userId || x.ParticipantUserIds.Contains(userId))
                .OrderByDescending(x => x.CreatedAtUtc)
                .ToList(), ct);

    /// <inheritdoc />
    public Task<VoteSessionRecord?> MutateSessionAsync(string code, Func<VoteSessionRecord, bool> mutator, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var session = s.Sessions.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal));
            if (session is null)
            {
                return ((VoteSessionRecord?)null, false);
            }

            var dirty = mutator(session);
            return (session, dirty);
        }, ct);

    /// <inheritdoc />
    public Task<bool> DeleteSessionAsync(string code, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var removed = s.Sessions.RemoveAll(x => string.Equals(x.Code, code, StringComparison.Ordinal));
            return (removed > 0, removed > 0);
        }, ct);

    /// <inheritdoc />
    public Task UpsertSwipeAsync(MatchSwipeRecord swipe, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            s.Swipes.RemoveAll(x => x.UserId == swipe.UserId && x.ItemId == swipe.ItemId);
            s.Swipes.Add(swipe);
            return (true, true);
        }, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<MatchSwipeRecord>> GetPositiveSwipesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        _file.ReadAsync<IReadOnlyList<MatchSwipeRecord>>(s =>
            s.Swipes.Where(x => x.WantToWatch && userIds.Contains(x.UserId)).ToList(), ct);

    /// <inheritdoc />
    public Task<int> PruneAsync(DateTimeOffset nowUtc, TimeSpan retention, CancellationToken ct) =>
        _file.UpdateAsync(s =>
        {
            var cutoff = nowUtc - retention;
            var removed = s.Sessions.RemoveAll(x => x.ClosedAtUtc.HasValue && x.ClosedAtUtc.Value < cutoff);
            return (removed, removed > 0);
        }, ct);

    /// <inheritdoc />
    public void Dispose() => _file.Dispose();

    private sealed class VoteFileState
    {
        public List<VoteSessionRecord> Sessions { get; set; } = [];
        public List<MatchSwipeRecord> Swipes { get; set; } = [];
    }
}
