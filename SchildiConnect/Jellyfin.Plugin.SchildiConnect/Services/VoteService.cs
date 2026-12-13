using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>Handles movie-night voting sessions and asynchronous match-finder swipes.</summary>
public interface IVoteService
{
    /// <summary>Creates a movie-night voting session with manual or auto-selected candidates.</summary>
    Task<ConnectOperationResult<VoteSessionDto>> CreateSessionAsync(User host, CreateVoteSessionRequest request, CancellationToken ct);

    /// <summary>Lists voting sessions visible to the caller.</summary>
    Task<ConnectOperationResult<IReadOnlyList<VoteSessionDto>>> GetSessionsAsync(User user, CancellationToken ct);

    /// <summary>Gets a single voting session by code (joining the caller if open).</summary>
    Task<ConnectOperationResult<VoteSessionDto>> GetSessionAsync(User user, string code, CancellationToken ct);

    /// <summary>Records a Yes/Maybe/No ballot for a candidate item.</summary>
    Task<ConnectOperationResult<VoteSessionDto>> CastVoteAsync(User user, string code, CastVoteRequest request, CancellationToken ct);

    /// <summary>Closes a voting session and determines the winning item.</summary>
    Task<ConnectOperationResult<VoteSessionDto>> CloseSessionAsync(User user, string code, CancellationToken ct);

    /// <summary>Returns privacy-safe minimal bridge data for <c>GET /SchildiConnect/v/{code}</c>.</summary>
    Task<BridgeRenderData?> GetVoteBridgeAsync(string code, CancellationToken ct);

    /// <summary>Records a match-finder swipe for the caller.</summary>
    Task<ConnectOperationResult<bool>> RecordSwipeAsync(User user, SwipeRequest request, CancellationToken ct);

    /// <summary>Finds common matches where caller and all specified users swiped right.</summary>
    Task<ConnectOperationResult<IReadOnlyList<VoteMatchItemDto>>> GetMatchesAsync(User user, IReadOnlyList<Guid> withUserIds, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IVoteService"/>.</summary>
public sealed class VoteService : IVoteService
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly IServerApplicationHost _serverHost;
    private readonly IVoteStore _store;
    private readonly IConnectConfigurationProvider _config;
    private readonly ILiveNotificationDispatcher _notifications;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="VoteService"/>.</summary>
    public VoteService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        IServerApplicationHost serverHost,
        IVoteStore store,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications)
        : this(userManager, libraryManager, userDataManager, serverHost, store, config, notifications, TimeProvider.System)
    {
    }

    internal VoteService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IUserDataManager userDataManager,
        IServerApplicationHost serverHost,
        IVoteStore store,
        IConnectConfigurationProvider config,
        ILiveNotificationDispatcher notifications,
        TimeProvider time)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _serverHost = serverHost;
        _store = store;
        _config = config;
        _notifications = notifications;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<VoteSessionDto>> CreateSessionAsync(User host, CreateVoteSessionRequest request, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting)
        {
            return ConnectOperationResult<VoteSessionDto>.Forbidden("Voting is disabled on this server.");
        }

        var participants = new List<User> { host };
        foreach (var pid in (request.ParticipantUserIds ?? []).Distinct())
        {
            if (pid == host.Id)
            {
                continue;
            }

            var p = _userManager.GetUserById(pid);
            if (p is not null && !ConnectHelper.IsDisabled(p))
            {
                participants.Add(p);
            }
        }

        var candidateIds = ResolveCandidates(host, participants, request);
        if (candidateIds.Count < 2)
        {
            return ConnectOperationResult<VoteSessionDto>.BadRequest("At least 2 accessible candidate items are required.");
        }

        var title = ConnectHelper.NormalizeOptionalText(request.Title, 120) ?? "Filmabend";
        var session = new VoteSessionRecord
        {
            Code = ConnectHelper.GenerateShortCode(8),
            Title = title,
            HostUserId = host.Id,
            Status = "Open",
            ParticipantUserIds = participants.Select(u => u.Id).ToList(),
            CandidateItemIds = candidateIds,
            CreatedAtUtc = _time.GetUtcNow()
        };

        await _store.AddSessionAsync(session, ct).ConfigureAwait(false);

        if (_config.Current.EnableLiveNotifications)
        {
            foreach (var participant in participants.Where(u => u.Id != host.Id))
            {
                await _notifications.NotifyUserAsync(
                    participant.Id,
                    host.Id,
                    $"Filmabend-Abstimmung von {host.Username}",
                    $"„{session.Title}“ – {candidateIds.Count} Titel zur Auswahl",
                    new Dictionary<string, string>
                    {
                        ["SchildiConnectKind"] = "VoteInvite",
                        ["SchildiVoteCode"] = session.Code
                    },
                    ct).ConfigureAwait(false);
            }
        }

        return ConnectOperationResult<VoteSessionDto>.Ok(MapSession(session, host));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IReadOnlyList<VoteSessionDto>>> GetSessionsAsync(User user, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting)
        {
            return ConnectOperationResult<IReadOnlyList<VoteSessionDto>>.Forbidden("Voting is disabled.");
        }

        var sessions = await _store.GetSessionsForUserAsync(user.Id, ct).ConfigureAwait(false);
        return ConnectOperationResult<IReadOnlyList<VoteSessionDto>>.Ok(
            sessions.Select(s => MapSession(s, user)).ToList());
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<VoteSessionDto>> GetSessionAsync(User user, string code, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting)
        {
            return ConnectOperationResult<VoteSessionDto>.Forbidden("Voting is disabled.");
        }

        var session = await _store.MutateSessionAsync(code, s =>
        {
            if (s.Status == "Open" && !s.ParticipantUserIds.Contains(user.Id))
            {
                s.ParticipantUserIds.Add(user.Id);
                return true;
            }

            return false;
        }, ct).ConfigureAwait(false);

        if (session is null)
        {
            return ConnectOperationResult<VoteSessionDto>.NotFound("Voting session not found.");
        }

        return ConnectOperationResult<VoteSessionDto>.Ok(MapSession(session, user));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<VoteSessionDto>> CastVoteAsync(User user, string code, CastVoteRequest request, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting)
        {
            return ConnectOperationResult<VoteSessionDto>.Forbidden("Voting is disabled.");
        }

        var normalizedChoice = request.Choice?.Trim() switch
        {
            var c when string.Equals(c, "Yes", StringComparison.OrdinalIgnoreCase) => "Yes",
            var c when string.Equals(c, "Maybe", StringComparison.OrdinalIgnoreCase) => "Maybe",
            var c when string.Equals(c, "No", StringComparison.OrdinalIgnoreCase) => "No",
            _ => null
        };

        if (normalizedChoice is null)
        {
            return ConnectOperationResult<VoteSessionDto>.BadRequest("Choice must be Yes, Maybe, or No.");
        }

        var invalidCandidate = false;
        var sessionClosed = false;
        var session = await _store.MutateSessionAsync(code, s =>
        {
            if (s.Status != "Open")
            {
                sessionClosed = true;
                return false;
            }

            if (!s.CandidateItemIds.Contains(request.ItemId))
            {
                invalidCandidate = true;
                return false;
            }

            if (!s.ParticipantUserIds.Contains(user.Id))
            {
                s.ParticipantUserIds.Add(user.Id);
            }

            s.Ballots[BallotKey(user.Id, request.ItemId)] = normalizedChoice;
            s.WinnerItemId = ComputeLeadingItemId(s);
            return true;
        }, ct).ConfigureAwait(false);

        if (session is null)
        {
            return ConnectOperationResult<VoteSessionDto>.NotFound("Voting session not found.");
        }

        if (sessionClosed)
        {
            return ConnectOperationResult<VoteSessionDto>.BadRequest("Voting session is already closed.");
        }

        if (invalidCandidate)
        {
            return ConnectOperationResult<VoteSessionDto>.BadRequest("Item is not a candidate in this session.");
        }

        return ConnectOperationResult<VoteSessionDto>.Ok(MapSession(session, user));
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<VoteSessionDto>> CloseSessionAsync(User user, string code, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting)
        {
            return ConnectOperationResult<VoteSessionDto>.Forbidden("Voting is disabled.");
        }

        var forbidden = false;
        var session = await _store.MutateSessionAsync(code, s =>
        {
            if (s.HostUserId != user.Id && !ConnectHelper.IsAdmin(user))
            {
                forbidden = true;
                return false;
            }

            s.Status = "Closed";
            s.ClosedAtUtc = _time.GetUtcNow();
            s.WinnerItemId = ComputeLeadingItemId(s);
            return true;
        }, ct).ConfigureAwait(false);

        if (session is null)
        {
            return ConnectOperationResult<VoteSessionDto>.NotFound("Voting session not found.");
        }

        if (forbidden)
        {
            return ConnectOperationResult<VoteSessionDto>.Forbidden("Only the host or an administrator may close this session.");
        }

        if (_config.Current.EnableLiveNotifications && session.WinnerItemId.HasValue)
        {
            var winnerItem = ConnectHelper.GetAccessibleItem(_libraryManager, session.WinnerItemId.Value, user);
            var winnerName = winnerItem?.Name ?? "Gewinner steht fest";
            foreach (var pid in session.ParticipantUserIds.Where(id => id != user.Id))
            {
                await _notifications.NotifyUserAsync(
                    pid,
                    user.Id,
                    $"Filmabend entschieden: {session.Title}",
                    $"Gewinner: „{winnerName}“",
                    new Dictionary<string, string>
                    {
                        ["SchildiConnectKind"] = "VoteWinner",
                        ["SchildiVoteCode"] = session.Code,
                        ["SchildiItemId"] = session.WinnerItemId.Value.ToString("N")
                    },
                    ct).ConfigureAwait(false);
            }
        }

        return ConnectOperationResult<VoteSessionDto>.Ok(MapSession(session, user));
    }

    /// <inheritdoc />
    public async Task<BridgeRenderData?> GetVoteBridgeAsync(string code, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting || string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var session = await _store.GetSessionAsync(code.Trim(), ct).ConfigureAwait(false);
        if (session is null)
        {
            return null;
        }

        return new BridgeRenderData
        {
            Code = session.Code,
            ServerId = _serverHost.SystemId ?? string.Empty,
            ServerName = _serverHost.FriendlyName ?? "Jellyfin"
        };
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<bool>> RecordSwipeAsync(User user, SwipeRequest request, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting)
        {
            return ConnectOperationResult<bool>.Forbidden("Voting is disabled.");
        }

        if (ConnectHelper.GetAccessibleItem(_libraryManager, request.ItemId, user) is null)
        {
            return ConnectOperationResult<bool>.NotFound("Item not found or not accessible.");
        }

        await _store.UpsertSwipeAsync(new MatchSwipeRecord
        {
            UserId = user.Id,
            ItemId = request.ItemId,
            WantToWatch = request.WantToWatch,
            UpdatedAtUtc = _time.GetUtcNow()
        }, ct).ConfigureAwait(false);

        return ConnectOperationResult<bool>.Ok(true);
    }

    /// <inheritdoc />
    public async Task<ConnectOperationResult<IReadOnlyList<VoteMatchItemDto>>> GetMatchesAsync(User user, IReadOnlyList<Guid> withUserIds, CancellationToken ct)
    {
        if (!_config.Current.EnableVoting)
        {
            return ConnectOperationResult<IReadOnlyList<VoteMatchItemDto>>.Forbidden("Voting is disabled.");
        }

        var targetIds = withUserIds.Where(id => id != Guid.Empty && id != user.Id).Distinct().ToList();
        if (targetIds.Count == 0)
        {
            return ConnectOperationResult<IReadOnlyList<VoteMatchItemDto>>.Ok([]);
        }

        var groupIds = new HashSet<Guid>(targetIds) { user.Id };
        var swipes = await _store.GetPositiveSwipesAsync(groupIds, ct).ConfigureAwait(false);
        var byItem = swipes.GroupBy(s => s.ItemId)
            .Where(g => groupIds.All(uid => g.Any(s => s.UserId == uid)))
            .ToList();

        var matches = new List<VoteMatchItemDto>();
        foreach (var group in byItem)
        {
            var item = ConnectHelper.GetAccessibleItem(_libraryManager, group.Key, user);
            if (item is null)
            {
                continue;
            }

            matches.Add(new VoteMatchItemDto
            {
                ItemId = item.Id,
                Item = ConnectHelper.ToItemSummary(item, item.Id),
                MatchedUsers = groupIds
                    .Select(uid => ConnectHelper.ToUserDto(_userManager.GetUserById(uid), uid))
                    .ToList()
            });
        }

        return ConnectOperationResult<IReadOnlyList<VoteMatchItemDto>>.Ok(matches);
    }

    private List<Guid> ResolveCandidates(User host, List<User> participants, CreateVoteSessionRequest request)
    {
        if (request.CandidateItemIds is { Count: > 0 })
        {
            return request.CandidateItemIds
                .Distinct()
                .Take(20)
                .Where(id => participants.All(u => ConnectHelper.GetAccessibleItem(_libraryManager, id, u) is not null))
                .ToList();
        }

        var query = new InternalItemsQuery(host)
        {
            IncludeItemTypes = [BaseItemKind.Movie],
            Recursive = true,
            IsPlayed = request.UnplayedOnly ? false : null,
            Genres = string.IsNullOrWhiteSpace(request.Genre) ? [] : [request.Genre.Trim()],
            Limit = 60
        };

        var pool = _libraryManager.GetItemList(query);
        var maxTicks = request.MaxRuntimeMinutes is > 0
            ? TimeSpan.FromMinutes(request.MaxRuntimeMinutes.Value).Ticks
            : (long?)null;

        var selected = new List<Guid>();
        var targetCount = Math.Clamp(request.AutoCandidateCount, 3, 20);
        foreach (var item in pool)
        {
            if (maxTicks.HasValue && item.RunTimeTicks is > 0 && item.RunTimeTicks.Value > maxTicks.Value)
            {
                continue;
            }

            var accessibleAndEligible = participants.All(p =>
            {
                var pItem = ConnectHelper.GetAccessibleItem(_libraryManager, item.Id, p);
                if (pItem is null)
                {
                    return false;
                }

                if (!request.UnplayedOnly)
                {
                    return true;
                }

                var ud = _userDataManager.GetUserData(p, pItem);
                return ud is null || !ud.Played;
            });

            if (accessibleAndEligible)
            {
                selected.Add(item.Id);
                if (selected.Count >= targetCount)
                {
                    break;
                }
            }
        }

        return selected;
    }

    private VoteSessionDto MapSession(VoteSessionRecord s, User viewer)
    {
        var completedUsers = s.ParticipantUserIds
            .Where(uid => s.CandidateItemIds.All(iid => s.Ballots.ContainsKey(BallotKey(uid, iid))))
            .ToList();
        var resultsVisible = s.Status == "Closed" || completedUsers.Contains(viewer.Id);

        var candidates = s.CandidateItemIds.Select(iid =>
        {
            var yes = 0;
            var maybe = 0;
            var no = 0;
            foreach (var uid in s.ParticipantUserIds)
            {
                if (!s.Ballots.TryGetValue(BallotKey(uid, iid), out var choice))
                {
                    continue;
                }

                if (choice == "Yes") yes++;
                else if (choice == "Maybe") maybe++;
                else if (choice == "No") no++;
            }

            s.Ballots.TryGetValue(BallotKey(viewer.Id, iid), out var myChoice);
            var item = ConnectHelper.GetAccessibleItem(_libraryManager, iid, viewer);

            return new VoteCandidateDto
            {
                ItemId = iid,
                Item = ConnectHelper.ToItemSummary(item, iid),
                YesCount = resultsVisible ? yes : 0,
                MaybeCount = resultsVisible ? maybe : 0,
                NoCount = resultsVisible ? no : 0,
                Score = resultsVisible ? (yes * 2) + maybe - (no * 2) : 0,
                MyChoice = myChoice
            };
        }).ToList();

        if (resultsVisible)
        {
            candidates = candidates.OrderByDescending(c => c.Score).ThenByDescending(c => c.YesCount).ToList();
        }

        var serverId = _serverHost.SystemId ?? string.Empty;
        var votePath = $"/SchildiConnect/v/{s.Code}";
        var pub = _config.Current.GetNormalizedPublicBaseUrl();
        var appUri = string.IsNullOrEmpty(serverId)
            ? $"schildi://vote/{s.Code}"
            : $"schildi://vote/{s.Code}?serverId={Uri.EscapeDataString(serverId)}";

        return new VoteSessionDto
        {
            Code = s.Code,
            Title = s.Title,
            Status = s.Status,
            Host = ConnectHelper.ToUserDto(_userManager.GetUserById(s.HostUserId), s.HostUserId),
            Participants = s.ParticipantUserIds
                .Select(uid => ConnectHelper.ToUserDto(_userManager.GetUserById(uid), uid))
                .ToList(),
            CompletedUserIds = completedUsers,
            Candidates = candidates,
            WinnerItemId = resultsVisible ? s.WinnerItemId : null,
            VotePath = votePath,
            PublicUrl = pub is not null ? $"{pub}{votePath}" : null,
            AppUri = appUri,
            CreatedAtUtc = s.CreatedAtUtc,
            ClosedAtUtc = s.ClosedAtUtc,
            ResultsVisible = resultsVisible,
            CanManage = viewer.Id == s.HostUserId || ConnectHelper.IsAdmin(viewer)
        };
    }

    private static Guid? ComputeLeadingItemId(VoteSessionRecord s)
    {
        if (s.CandidateItemIds.Count == 0 || s.Ballots.Count == 0)
        {
            return null;
        }

        Guid? best = null;
        var bestScore = int.MinValue;
        var bestYes = -1;

        foreach (var iid in s.CandidateItemIds)
        {
            var yes = 0;
            var maybe = 0;
            var no = 0;
            foreach (var uid in s.ParticipantUserIds)
            {
                if (!s.Ballots.TryGetValue(BallotKey(uid, iid), out var choice))
                {
                    continue;
                }

                if (choice == "Yes") yes++;
                else if (choice == "Maybe") maybe++;
                else if (choice == "No") no++;
            }

            var score = (yes * 2) + maybe - (no * 2);
            if (score > bestScore || (score == bestScore && yes > bestYes))
            {
                bestScore = score;
                bestYes = yes;
                best = iid;
            }
        }

        return best;
    }

    private static string BallotKey(Guid userId, Guid itemId) => $"{userId:N}:{itemId:N}";
}
