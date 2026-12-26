namespace Jellyfin.Plugin.SchildiStats.Models;

/// <summary>Payload for <c>POST /SchildiStats/ReadingSession</c> reported by SchildiBooks.</summary>
public sealed class ReadingSessionRequest
{
    /// <summary>Gets or sets book item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets active reading duration in seconds (15–14400).</summary>
    public int DurationSeconds { get; set; }

    /// <summary>Gets or sets optional pages read during the session.</summary>
    public int? PagesRead { get; set; }

    /// <summary>Gets or sets optional session end timestamp (defaults to now).</summary>
    public DateTimeOffset? EndedAtUtc { get; set; }

    /// <summary>Gets or sets optional client name (e.g. "SchildiBooks").</summary>
    public string? ClientName { get; set; }
}

/// <summary>Genre share entry inside a Wrapped recap.</summary>
public sealed class WrappedGenreDto
{
    /// <summary>Gets or sets genre name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets seconds watched/read in this genre.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets share percentage of filtered session time (may sum above 100 across multi-genre titles).</summary>
    public double Percentage { get; set; }
}

/// <summary>First or last notable title of a Wrapped period.</summary>
public sealed class WrappedMomentDto
{
    /// <summary>Gets or sets item ID (the series ID for episodes).</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets display name (the series name for episodes).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets item type (e.g. Movie, Series, Audio, Book, AudioBook).</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets UTC date (yyyy-MM-dd).</summary>
    public string Date { get; set; } = string.Empty;
}

/// <summary>Yearly or monthly Schildi Wrapped summary returned by <c>GET /SchildiStats/Wrapped</c>.</summary>
public sealed class WrappedReportDto
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets target year (e.g. 2026).</summary>
    public int Year { get; set; }

    /// <summary>Gets or sets optional target month (1–12; null = full year).</summary>
    public int? Month { get; set; }

    /// <summary>Gets or sets total active seconds in period.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets total sessions in period.</summary>
    public int TotalSessions { get; set; }

    /// <summary>Gets or sets distinct active days in period.</summary>
    public int ActiveDays { get; set; }

    /// <summary>Gets or sets longest consecutive active day streak in period.</summary>
    public int LongestStreakDays { get; set; }

    /// <summary>Gets or sets current streak in days.</summary>
    public int CurrentStreakDays { get; set; }

    /// <summary>Gets or sets peak viewing hour of day (0–23 UTC).</summary>
    public int PeakHourUtc { get; set; }

    /// <summary>Gets or sets fun chronotype key (EarlyBird, Daytime, Evening, NightOwl).</summary>
    public string Chronotype { get; set; } = "Evening";

    /// <summary>Gets or sets date of the biggest single binge day (yyyy-MM-dd), if any.</summary>
    public string? BingeDayDate { get; set; }

    /// <summary>Gets or sets active seconds on the biggest binge day.</summary>
    public long BingeDaySeconds { get; set; }

    /// <summary>Gets or sets category breakdown.</summary>
    public StatsBreakdownDto Breakdown { get; set; } = new();

    /// <summary>Gets or sets top titles in period.</summary>
    public IReadOnlyList<TopItemDto> TopItems { get; set; } = [];

    /// <summary>Gets or sets top genres in period.</summary>
    public IReadOnlyList<WrappedGenreDto> TopGenres { get; set; } = [];

    /// <summary>Gets or sets unlocked milestone keys (e.g. "100Hours", "Streak7", "Bookworm").</summary>
    public IReadOnlyList<string> Milestones { get; set; } = [];

    /// <summary>Gets or sets the most watched movies.</summary>
    public IReadOnlyList<TopItemDto> TopMovies { get; set; } = [];

    /// <summary>Gets or sets the most watched series (episodes count toward their series).</summary>
    public IReadOnlyList<TopItemDto> TopSeries { get; set; } = [];

    /// <summary>Gets or sets the most played songs (<see cref="TopItemDto.Subtitle"/> = artist).</summary>
    public IReadOnlyList<TopItemDto> TopSongs { get; set; } = [];

    /// <summary>Gets or sets the most played artists (ItemId = artist item, empty if unknown).</summary>
    public IReadOnlyList<TopItemDto> TopArtists { get; set; } = [];

    /// <summary>Gets or sets the most played albums (<see cref="TopItemDto.Subtitle"/> = artist).</summary>
    public IReadOnlyList<TopItemDto> TopAlbums { get; set; } = [];

    /// <summary>Gets or sets the most read books and audiobooks.</summary>
    public IReadOnlyList<TopItemDto> TopBooks { get; set; } = [];

    /// <summary>Gets or sets active seconds per calendar month (12 entries, January first).</summary>
    public IReadOnlyList<long> MonthlySeconds { get; set; } = [];

    /// <summary>Gets or sets the number of distinct titles played or read.</summary>
    public int DistinctTitles { get; set; }

    /// <summary>Gets or sets the number of distinct songs played.</summary>
    public int DistinctSongs { get; set; }

    /// <summary>Gets or sets the number of distinct artists played.</summary>
    public int DistinctArtists { get; set; }

    /// <summary>Gets or sets active seconds per medium (<c>Video</c>, <c>Music</c>, <c>Books</c>), always unfiltered –
    /// lets a filtered recap point to the other ones.</summary>
    public IReadOnlyDictionary<string, long> MediaSeconds { get; set; } = new Dictionary<string, long>();

    /// <summary>Gets or sets total active seconds in the previous year with the same media filter; null for monthly recaps.</summary>
    public long? PreviousYearSeconds { get; set; }

    /// <summary>Gets or sets active seconds per UTC hour of day (24 entries, 0–23 UTC).</summary>
    public IReadOnlyList<long> HourlySeconds { get; set; } = [];

    /// <summary>Gets or sets audiobook active seconds in the period (also included in <see cref="StatsBreakdownDto.AudioSeconds"/>).</summary>
    public long AudiobookSeconds { get; set; }

    /// <summary>Gets or sets the top titles defining the record binge day (strongest series and movie for video, else strongest title).</summary>
    public IReadOnlyList<TopItemDto> BingeDayTitles { get; set; } = [];

    /// <summary>Gets or sets the top titles defining the busiest month (yearly recaps only).</summary>
    public IReadOnlyList<TopItemDto> BusiestMonthTitles { get; set; } = [];

    /// <summary>Gets or sets the first notable title of the period (skipping brief previews).</summary>
    public WrappedMomentDto? FirstTitle { get; set; }

    /// <summary>Gets or sets the last notable title of the period (skipping brief previews).</summary>
    public WrappedMomentDto? LastTitle { get; set; }

    /// <summary>Gets or sets up to 40 distinct title IDs ordered by active time (series for episodes, album for songs).</summary>
    public IReadOnlyList<Guid> WallItemIds { get; set; } = [];
}

/// <summary>Anonymous server-wide yearly recap (<c>GET /SchildiStats/ServerYear</c>).</summary>
public sealed class ServerYearDto
{
    /// <summary>Gets or sets how many opted-in users were active during the year.</summary>
    public int Participants { get; set; }

    /// <summary>Gets or sets combined active seconds across all opted-in participants.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets up to three top movies ranked by distinct viewers, then watch time.</summary>
    public IReadOnlyList<ServerYearItemDto> TopMovies { get; set; } = [];

    /// <summary>Gets or sets up to three top series ranked by distinct viewers, then watch time.</summary>
    public IReadOnlyList<ServerYearItemDto> TopSeries { get; set; } = [];

    /// <summary>Gets or sets up to three top non-video titles (albums for music, titles for books).</summary>
    public IReadOnlyList<ServerYearItemDto> TopTitles { get; set; } = [];
}

/// <summary>A single title entry in <see cref="ServerYearDto"/> without exposing other usernames.</summary>
public sealed class ServerYearItemDto
{
    /// <summary>Gets or sets item ID (series ID for episodes, album ID for music).</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets display name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets item type.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets how many distinct opted-in users watched, listened to, or read this title.</summary>
    public int Viewers { get; set; }
}

/// <summary>The opted-in user whose year looks most like the caller's (<c>GET /SchildiStats/Buddy</c>).</summary>
public sealed class BuddyDto
{
    /// <summary>Gets or sets the buddy's user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets the buddy's username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets optional image tag.</summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>Gets or sets how many titles both watched.</summary>
    public int SharedCount { get; set; }

    /// <summary>Gets or sets the cosine/Ochiai overlap percentage (<c>shared / sqrt(mine * theirs)</c>, 0–100).</summary>
    public int MatchPercent { get; set; }

    /// <summary>Gets or sets up to three shared titles, the caller's most watched first.</summary>
    public IReadOnlyList<string> SharedTitles { get; set; } = [];
}

/// <summary>Opt-in server leaderboard entry returned by <c>GET /SchildiStats/Leaderboard</c>.</summary>
public sealed class LeaderboardEntryDto
{
    /// <summary>Gets or sets 1-based rank.</summary>
    public int Rank { get; set; }

    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets optional image tag.</summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>Gets or sets total active seconds in the requested window.</summary>
    public long TotalSeconds { get; set; }

    /// <summary>Gets or sets current active day streak.</summary>
    public int CurrentStreakDays { get; set; }

    /// <summary>Gets or sets whether this entry is the calling user.</summary>
    public bool IsCurrentUser { get; set; }
}

/// <summary>Daily quota status for a user (<c>GET /SchildiStats/Quota</c>).</summary>
public sealed class QuotaStatusDto
{
    /// <summary>Gets or sets target user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets username.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets whether a daily limit is configured for this user.</summary>
    public bool HasQuota { get; set; }

    /// <summary>Gets or sets base daily minute limit (0 = unlimited).</summary>
    public int DailyLimitMinutes { get; set; }

    /// <summary>Gets or sets admin-granted bonus minutes for today.</summary>
    public int TodayBonusMinutes { get; set; }

    /// <summary>Gets or sets effective total allowed minutes today.</summary>
    public int EffectiveLimitMinutes { get; set; }

    /// <summary>Gets or sets active minutes used today (including live session delta).</summary>
    public int UsedMinutesToday { get; set; }

    /// <summary>Gets or sets remaining minutes today.</summary>
    public int RemainingMinutesToday { get; set; }

    /// <summary>Gets or sets whether today's quota has been reached.</summary>
    public bool IsExceeded { get; set; }
}

/// <summary>Admin payload for <c>PUT /SchildiStats/Quotas/{userId}</c>.</summary>
public sealed class SetUserQuotaRequest
{
    /// <summary>Gets or sets daily limit in minutes (0 = remove quota, max 1440).</summary>
    public int DailyLimitMinutes { get; set; }
}

/// <summary>Admin payload for <c>POST /SchildiStats/Quotas/{userId}/Bonus</c>.</summary>
public sealed class GrantQuotaBonusRequest
{
    /// <summary>Gets or sets bonus minutes to add for today (1–240).</summary>
    public int BonusMinutes { get; set; } = 15;
}
