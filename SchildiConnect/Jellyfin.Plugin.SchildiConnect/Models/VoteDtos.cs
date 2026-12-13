namespace Jellyfin.Plugin.SchildiConnect.Models;

/// <summary>Candidate item inside a movie-night voting session.</summary>
public sealed class VoteCandidateDto
{
    /// <summary>Gets or sets the item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item metadata.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets yes vote count (visible once caller voted or session closed).</summary>
    public int YesCount { get; set; }

    /// <summary>Gets or sets maybe vote count.</summary>
    public int MaybeCount { get; set; }

    /// <summary>Gets or sets no/veto vote count.</summary>
    public int NoCount { get; set; }

    /// <summary>Gets or sets weighted tally score (Yes*2 + Maybe - No*2).</summary>
    public int Score { get; set; }

    /// <summary>Gets or sets the caller's own vote choice (Yes, Maybe, No, or null).</summary>
    public string? MyChoice { get; set; }
}

/// <summary>Movie-night voting session returned by <c>/SchildiConnect/Vote/Sessions</c>.</summary>
public sealed class VoteSessionDto
{
    /// <summary>Gets or sets the short join/QR code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the session title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the status (Open or Closed).</summary>
    public string Status { get; set; } = "Open";

    /// <summary>Gets or sets the host user.</summary>
    public ConnectUserDto Host { get; set; } = new();

    /// <summary>Gets or sets invited/participating users.</summary>
    public IReadOnlyList<ConnectUserDto> Participants { get; set; } = [];

    /// <summary>Gets or sets users who have completed voting on all candidates.</summary>
    public IReadOnlyList<Guid> CompletedUserIds { get; set; } = [];

    /// <summary>Gets or sets candidate media items.</summary>
    public IReadOnlyList<VoteCandidateDto> Candidates { get; set; } = [];

    /// <summary>Gets or sets the winning item ID once closed or unanimous.</summary>
    public Guid? WinnerItemId { get; set; }

    /// <summary>Gets or sets the relative QR bridge path (/SchildiConnect/v/{code}).</summary>
    public string VotePath { get; set; } = string.Empty;

    /// <summary>Gets or sets the public QR URL if configured.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>Gets or sets the Schildi deep-link URI.</summary>
    public string AppUri { get; set; } = string.Empty;

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets optional close timestamp.</summary>
    public DateTimeOffset? ClosedAtUtc { get; set; }

    /// <summary>Gets or sets whether tallies are currently revealed to the caller.</summary>
    public bool ResultsVisible { get; set; }

    /// <summary>Gets or sets whether the caller can close/delete the session.</summary>
    public bool CanManage { get; set; }
}

/// <summary>Payload for <c>POST /SchildiConnect/Vote/Sessions</c>.</summary>
public sealed class CreateVoteSessionRequest
{
    /// <summary>Gets or sets an optional session title.</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets invited participant user IDs.</summary>
    public IReadOnlyList<Guid> ParticipantUserIds { get; set; } = [];

    /// <summary>Gets or sets explicit candidate item IDs (if empty, auto-picks unplayed items).</summary>
    public IReadOnlyList<Guid> CandidateItemIds { get; set; } = [];

    /// <summary>Gets or sets optional genre filter when auto-generating candidates.</summary>
    public string? Genre { get; set; }

    /// <summary>Gets or sets optional max runtime in minutes when auto-generating candidates.</summary>
    public int? MaxRuntimeMinutes { get; set; }

    /// <summary>Gets or sets whether auto-generated candidates should be unplayed by all participants.</summary>
    public bool UnplayedOnly { get; set; } = true;

    /// <summary>Gets or sets candidate count for auto-generation (3–20, default 8).</summary>
    public int AutoCandidateCount { get; set; } = 8;
}

/// <summary>Payload for casting a ballot inside a voting session.</summary>
public sealed class CastVoteRequest
{
    /// <summary>Gets or sets the candidate item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the choice: Yes, Maybe, or No.</summary>
    public string Choice { get; set; } = "Yes";
}

/// <summary>Payload for recording an asynchronous match-finder swipe.</summary>
public sealed class SwipeRequest
{
    /// <summary>Gets or sets the item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets true for right-swipe (want to watch), false for pass.</summary>
    public bool WantToWatch { get; set; }
}

/// <summary>Shared match item returned by <c>GET /SchildiConnect/Vote/Matches</c>.</summary>
public sealed class VoteMatchItemDto
{
    /// <summary>Gets or sets the matched item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item metadata.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets the matching users who all swiped right.</summary>
    public IReadOnlyList<ConnectUserDto> MatchedUsers { get; set; } = [];
}
