using System.Globalization;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MusicTrack = MediaBrowser.Controller.Entities.Audio.Audio;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Generates yearly/monthly Schildi Wrapped summaries and opt-in server leaderboards.</summary>
public interface IWrappedService
{
    /// <summary>Builds a yearly or monthly Wrapped recap for the caller (or target user for admins),
    /// optionally for one medium only (<c>media</c> = <c>video</c>, <c>music</c> or <c>books</c>).</summary>
    Task<StatsOperationResult<WrappedReportDto>> GetWrappedAsync(User caller, Guid? targetUserId, int? year, int? month, string? media, CancellationToken ct);

    /// <summary>Builds the opt-in server leaderboard over the requested number of days.</summary>
    Task<StatsOperationResult<IReadOnlyList<LeaderboardEntryDto>>> GetLeaderboardAsync(User caller, int days, CancellationToken ct);

    /// <summary>Finds the user whose year shares the most titles with the caller's, among users
    /// who opted into the leaderboard (NotFound when nobody shares at least two titles).</summary>
    Task<StatsOperationResult<BuddyDto>> GetBuddyAsync(User caller, int? year, string? media, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IWrappedService"/>.</summary>
public sealed class WrappedService : IWrappedService
{
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _library;
    private readonly IUserDataManager? _userData;
    private readonly IStatsStore _store;
    private readonly IStatsConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="WrappedService"/>.</summary>
    public WrappedService(IUserManager userManager, ILibraryManager library, IUserDataManager userData, IStatsStore store, IStatsConfigurationProvider config)
        : this(userManager, library, store, config, TimeProvider.System, userData)
    {
    }

    internal WrappedService(IUserManager userManager, ILibraryManager library, IStatsStore store, IStatsConfigurationProvider config, TimeProvider time, IUserDataManager? userData = null)
    {
        _userManager = userManager;
        _library = library;
        _userData = userData;
        _store = store;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<WrappedReportDto>> GetWrappedAsync(User caller, Guid? targetUserId, int? year, int? month, string? media, CancellationToken ct)
    {
        if (!_config.Current.EnableWrapped)
            return StatsOperationResult<WrappedReportDto>.Forbidden("Wrapped recaps are disabled.");

        var target = caller;
        if (targetUserId.HasValue && targetUserId.Value != Guid.Empty && targetUserId.Value != caller.Id)
        {
            if (!StatsCategoryHelper.IsAdmin(caller))
                return StatsOperationResult<WrappedReportDto>.Forbidden("Only administrators can view other users' Wrapped.");
            target = _userManager.GetUserById(targetUserId.Value);
            if (target is null) return StatsOperationResult<WrappedReportDto>.NotFound("Target user not found.");
        }

        var now = _time.GetUtcNow();
        var resolvedYear = Math.Clamp(year ?? now.Year, 2000, now.Year + 1);
        DateOnly fromDay;
        DateOnly toDay;
        if (month.HasValue)
        {
            var m = Math.Clamp(month.Value, 1, 12);
            fromDay = new DateOnly(resolvedYear, m, 1);
            toDay = new DateOnly(resolvedYear, m, DateTime.DaysInMonth(resolvedYear, m));
        }
        else
        {
            fromDay = new DateOnly(resolvedYear, 1, 1);
            toDay = new DateOnly(resolvedYear, 12, 31);
        }

        var fromUtc = new DateTimeOffset(fromDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toUtc = new DateTimeOffset(toDay.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
        var sessions = await _store.GetSessionsAsync(target.Id, fromUtc, toUtc, ct).ConfigureAwait(false);

        // Medienart je Sitzung, wie die drei Schildi-Apps sie trennen. "Audio" fasst
        // Musik und Hörbücher zusammen – die Bibliothek sagt, was was ist.
        var lookedUp = new Dictionary<Guid, BaseItem?>();
        BaseItem? Lookup(Guid id)
        {
            if (!lookedUp.TryGetValue(id, out var item)) lookedUp[id] = item = _library.GetItemById(id);
            return item;
        }

        string? MediumOf(StatsSessionRecord s) => WrappedMetrics.MediumOfSession(s, Lookup);

        var mediaSeconds = new Dictionary<string, long>();
        foreach (var s in sessions)
        {
            if (MediumOf(s) is { } m) mediaSeconds[m] = mediaSeconds.GetValueOrDefault(m) + s.ActiveSeconds;
        }

        var medium = WrappedMetrics.ParseMedium(media);
        IEnumerable<(DateOnly Day, string ItemType, long Seconds)> perDay;
        if (medium is null)
        {
            var buckets = await _store.GetDailyBucketsAsync(target.Id, fromDay, toDay, ct).ConfigureAwait(false);
            perDay = buckets
                .Select(b => (Ok: DateOnly.TryParseExact(b.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day), Day: day, b.ItemType, b.TotalSeconds))
                .Where(x => x.Ok)
                .Select(x => (x.Day, x.ItemType, x.TotalSeconds));
        }
        else
        {
            // ponytail: gefiltert zählen die Sitzungen statt der Tagessummen (die kennen nur "Audio");
            // ist die Sitzungs-Aufbewahrung kürzer als das Jahr, fehlt der Rest – dann Tagessummen je Medium führen.
            sessions = sessions.Where(s => MediumOf(s) == medium).ToList();
            perDay = sessions.Select(s => (DateOnly.FromDateTime(s.StartedAtUtc.UtcDateTime), s.ItemType, s.ActiveSeconds));
        }

        long? previousYearSeconds = null;
        if (!month.HasValue)
        {
            previousYearSeconds = await ComputePreviousYearSecondsAsync(target.Id, resolvedYear - 1, medium, Lookup, ct).ConfigureAwait(false);
        }

        var breakdown = new StatsBreakdownDto();
        var dayTotals = new Dictionary<DateOnly, long>();
        var monthly = new long[12];
        foreach (var (d, itemType, seconds) in perDay)
        {
            StatsCategoryHelper.AddToBreakdown(breakdown, itemType, seconds);
            dayTotals[d] = dayTotals.GetValueOrDefault(d) + seconds;
            monthly[d.Month - 1] += seconds;
        }

        var totalSeconds = dayTotals.Values.Sum();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (currentStreak, longestStreak) = StatsCategoryHelper.ComputeStreaks(dayTotals.Where(k => k.Value > 0).Select(k => k.Key), today);

        var bingeDay = dayTotals.OrderByDescending(k => k.Value).FirstOrDefault();

        // Peak viewing hour & chronotype
        var hourTotals = new long[24];
        foreach (var s in sessions)
        {
            hourTotals[s.StartedAtUtc.Hour] += s.ActiveSeconds;
        }

        var peakHour = Array.IndexOf(hourTotals, hourTotals.Max());
        var chronotype = peakHour switch
        {
            >= 5 and < 11 => "EarlyBird",
            >= 11 and < 17 => "Daytime",
            >= 17 and < 22 => "Evening",
            _ => "NightOwl"
        };

        var topGenres = WrappedMetrics.ComputeTopGenres(sessions);

        var topItems = sessions
            .GroupBy(s => s.SeriesId ?? s.ItemId)
            .Select(g =>
            {
                var sample = g.First();
                return new TopItemDto
                {
                    ItemId = g.Key,
                    Name = sample.SeriesName ?? sample.ItemName,
                    ItemType = sample.SeriesId.HasValue ? "Series" : sample.ItemType,
                    SeriesName = sample.SeriesName,
                    SeriesId = sample.SeriesId,
                    TotalSeconds = g.Sum(x => x.ActiveSeconds),
                    SessionCount = g.Count()
                };
            })
            .OrderByDescending(x => x.TotalSeconds)
            .Take(5)
            .ToList();

        // Bestenlisten je Medienart; die Bibliothek liefert Interpret und Album.
        var songs = new List<StatsSessionRecord>();
        var tracks = new Dictionary<Guid, MusicTrack>();
        var books = new List<StatsSessionRecord>();
        var audiobookSeconds = 0L;
        foreach (var s in sessions)
        {
            if (s.ItemType == "Book") { books.Add(s); continue; }
            if (WrappedMetrics.IsAudiobook(s, Lookup)) { books.Add(s); audiobookSeconds += s.ActiveSeconds; continue; }
            if (s.ItemType != "Audio") continue;
            if (Lookup(s.ItemId) is MusicTrack track) { tracks[s.ItemId] = track; songs.Add(s); }
        }

        long? RunTime(Guid id) => Lookup(id)?.RunTimeTicks;
        // Gleichstand bei Sichtungen/Zeit entscheidet der Geschmack: Herz vor Daumen hoch vor nichts vor Daumen runter.
        int Taste(Guid id) => Lookup(id) is { } item && _userData?.GetUserData(target, item) is { } d
            ? d.IsFavorite ? 2 : d.Likes switch { true => 1, false => -1, null => 0 }
            : 0;
        // Nur angefangene Filme (0 Sichtungen) sind keine Top-Filme; sie stehen hinten, also reicht das Filtern nach Take.
        var topMovies = Rank(sessions.Where(s => s.ItemType == "Movie"), s => s.ItemId,
            g => new TopItemDto { ItemId = g.Key, Name = g.First().ItemName, ItemType = "Movie", Plays = StatsCategoryHelper.Plays("Movie", g, RunTime) }, Taste)
            .Where(m => m.Plays > 0).ToList();
        var topSeries = Rank(sessions.Where(s => s.SeriesId.HasValue), s => s.SeriesId!.Value,
            g => new TopItemDto { ItemId = g.Key, Name = g.First().SeriesName ?? g.First().ItemName, ItemType = "Series", SeriesId = g.Key, SeriesName = g.First().SeriesName, Plays = StatsCategoryHelper.Plays("Series", g, RunTime) }, Taste);
        var topBooks = Rank(books, s => s.ItemId,
            g => new TopItemDto { ItemId = g.Key, Name = g.First().ItemName, ItemType = WrappedMetrics.IsAudiobook(g.First(), Lookup) ? "AudioBook" : "Book" });
        string? Artist(StatsSessionRecord s) => ArtistOf(tracks[s.ItemId]);
        Guid AlbumId(StatsSessionRecord s) => WrappedMetrics.AlbumIdOf(tracks[s.ItemId], Lookup);
        var topSongs = Rank(songs, s => s.ItemId,
            g => new TopItemDto { ItemId = g.Key, Name = g.First().ItemName, ItemType = "Audio", Subtitle = Artist(g.First()) });
        var topAlbums = Rank(songs.Where(s => AlbumId(s) != Guid.Empty), AlbumId,
            g => new TopItemDto { ItemId = g.Key, Name = tracks[g.First().ItemId].Album ?? string.Empty, ItemType = "MusicAlbum", Subtitle = Artist(g.First()) });
        // ponytail: Interpreten nach Namen gruppiert (wie Jellyfin selbst); GetArtist liefert das vorhandene Objekt.
        var topArtists = Rank(songs.Where(s => Artist(s) is not null), s => Artist(s)!.ToUpperInvariant(),
            g => { var name = Artist(g.First())!; return new TopItemDto { ItemId = _library.GetArtist(name)?.Id ?? Guid.Empty, Name = name, ItemType = "MusicArtist" }; });

        var bingeDayTitles = bingeDay.Value > 0
            ? WrappedMetrics.ComputeHighlights(sessions.Where(s => DateOnly.FromDateTime(s.StartedAtUtc.UtcDateTime) == bingeDay.Key), medium, Lookup)
            : [];
        var maxMonthSeconds = monthly.Max();
        var busiestMonthTitles = !month.HasValue && maxMonthSeconds > 0
            ? WrappedMetrics.ComputeHighlights(sessions.Where(s => s.StartedAtUtc.UtcDateTime.Month == Array.IndexOf(monthly, maxMonthSeconds) + 1), medium, Lookup)
            : [];
        var (firstTitle, lastTitle) = WrappedMetrics.ComputeFirstAndLast(sessions, Lookup);
        var wallItemIds = WrappedMetrics.ComputeWallItemIds(sessions, Lookup);

        var milestones = new List<string>();
        if (totalSeconds >= 3600 * 10) milestones.Add("10Hours");
        if (totalSeconds >= 3600 * 100) milestones.Add("100Hours");
        if (totalSeconds >= 3600 * 500) milestones.Add("500Hours");
        if (longestStreak >= 7) milestones.Add("Streak7");
        if (longestStreak >= 30) milestones.Add("Streak30");
        if (breakdown.BookSeconds + audiobookSeconds >= 3600 * 10) milestones.Add("Bookworm");
        if (chronotype == "NightOwl" && totalSeconds >= 3600) milestones.Add("NightOwl");

        return StatsOperationResult<WrappedReportDto>.Ok(new WrappedReportDto
        {
            UserId = target.Id,
            UserName = target.Username,
            Year = resolvedYear,
            Month = month.HasValue ? Math.Clamp(month.Value, 1, 12) : null,
            TotalSeconds = totalSeconds,
            TotalSessions = sessions.Count,
            ActiveDays = dayTotals.Count(k => k.Value > 0),
            LongestStreakDays = longestStreak,
            CurrentStreakDays = currentStreak,
            PeakHourUtc = peakHour,
            Chronotype = chronotype,
            BingeDayDate = bingeDay.Value > 0 ? bingeDay.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            BingeDaySeconds = bingeDay.Value,
            Breakdown = breakdown,
            TopItems = topItems,
            TopGenres = topGenres,
            Milestones = milestones,
            TopMovies = topMovies,
            TopSeries = topSeries,
            TopSongs = topSongs,
            TopArtists = topArtists,
            TopAlbums = topAlbums,
            TopBooks = topBooks,
            MonthlySeconds = monthly,
            DistinctTitles = sessions.Select(s => s.SeriesId ?? s.ItemId).Distinct().Count(),
            DistinctSongs = tracks.Count,
            DistinctArtists = songs.Select(Artist).Where(a => a is not null).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            MediaSeconds = mediaSeconds,
            PreviousYearSeconds = previousYearSeconds,
            HourlySeconds = hourTotals,
            AudiobookSeconds = audiobookSeconds,
            BingeDayTitles = bingeDayTitles,
            BusiestMonthTitles = busiestMonthTitles,
            FirstTitle = firstTitle,
            LastTitle = lastTitle,
            WallItemIds = wallItemIds
        });
    }

    private async Task<long> ComputePreviousYearSecondsAsync(Guid userId, int previousYear, string? medium, Func<Guid, BaseItem?> lookup, CancellationToken ct)
    {
        var fromDay = new DateOnly(previousYear, 1, 1);
        var toDay = new DateOnly(previousYear, 12, 31);
        if (medium is null)
        {
            var buckets = await _store.GetDailyBucketsAsync(userId, fromDay, toDay, ct).ConfigureAwait(false);
            return buckets
                .Where(b => DateOnly.TryParseExact(b.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                .Sum(b => b.TotalSeconds);
        }

        var fromUtc = new DateTimeOffset(fromDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var toUtc = new DateTimeOffset(toDay.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
        var prevSessions = await _store.GetSessionsAsync(userId, fromUtc, toUtc, ct).ConfigureAwait(false);
        return prevSessions.Where(s => WrappedMetrics.MediumOfSession(s, lookup) == medium).Sum(s => s.ActiveSeconds);
    }

    /// <inheritdoc />
    public async Task<StatsOperationResult<BuddyDto>> GetBuddyAsync(User caller, int? year, string? media, CancellationToken ct)
    {
        if (!_config.Current.EnableWrapped || !_config.Current.EnableLeaderboard)
            return StatsOperationResult<BuddyDto>.Forbidden("Buddies need Wrapped and the leaderboard.");

        // Nur wer der Bestenliste zugestimmt hat, taucht bei anderen auf – wie dort.
        var prefs = await _store.GetAllPreferencesAsync(ct).ConfigureAwait(false);
        var optedIn = prefs.Where(p => p.Value.ShowOnLeaderboard == true && p.Key != caller.Id).Select(p => p.Key).ToHashSet();
        if (optedIn.Count == 0) return StatsOperationResult<BuddyDto>.NotFound("Nobody to compare with.");

        var now = _time.GetUtcNow();
        var from = new DateTimeOffset(Math.Clamp(year ?? now.Year, 2000, now.Year + 1), 1, 1, 0, 0, 0, TimeSpan.Zero);
        var sessions = await _store.GetSessionsAsync(null, from, from.AddYears(1).AddTicks(-1), ct).ConfigureAwait(false);
        var medium = WrappedMetrics.ParseMedium(media);
        var lookedUp = new Dictionary<Guid, BaseItem?>();
        BaseItem? Lookup(Guid id)
        {
            if (!lookedUp.TryGetValue(id, out var item)) lookedUp[id] = item = _library.GetItemById(id);
            return item;
        }

        // Titel je Nutzer (Folgen zählen zur Serie) mit Name und eigener Zeit.
        var titles = sessions
            .Where(s => (s.UserId == caller.Id || optedIn.Contains(s.UserId)) && (medium is null || WrappedMetrics.MediumOfSession(s, Lookup) == medium))
            .GroupBy(s => s.UserId)
            .ToDictionary(g => g.Key, g => g.GroupBy(s => s.SeriesId ?? s.ItemId)
                .ToDictionary(t => t.Key, t => (Name: t.First().SeriesName ?? t.First().ItemName, Seconds: t.Sum(x => x.ActiveSeconds))));
        if (!titles.TryGetValue(caller.Id, out var mine)) return StatsOperationResult<BuddyDto>.NotFound("No titles this year.");

        // Auswahl und Prozentzahl nutzen dasselbe Maß (geteilt / sqrt(meine * deren)):
        // weder Masse noch winzige Listen verzerren die Ähnlichkeit.
        var best = titles.Where(kv => kv.Key != caller.Id)
            .Select(kv =>
            {
                var shared = mine.Keys.Where(kv.Value.ContainsKey).ToList();
                var score = WrappedMetrics.ComputeBuddySimilarity(shared.Count, mine.Count, kv.Value.Count);
                return (UserId: kv.Key, Shared: shared, Theirs: kv.Value.Count, Score: score);
            })
            .Where(x => x.Shared.Count >= 2)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Shared.Count)
            .FirstOrDefault();
        if (best.Shared is null || _userManager.GetUserById(best.UserId) is not { } buddy)
            return StatsOperationResult<BuddyDto>.NotFound("No buddy this year.");

        return StatsOperationResult<BuddyDto>.Ok(new BuddyDto
        {
            UserId = buddy.Id,
            UserName = buddy.Username,
            PrimaryImageTag = buddy.ProfileImage is not null ? buddy.Id.ToString("N")[..8] : null,
            SharedCount = best.Shared.Count,
            MatchPercent = WrappedMetrics.ComputeBuddyMatchPercent(best.Shared.Count, mine.Count, best.Theirs),
            SharedTitles = best.Shared.OrderByDescending(id => mine[id].Seconds).Take(3).Select(id => mine[id].Name).ToList()
        });
    }

    private static string? ArtistOf(MusicTrack track) =>
        track.AlbumArtists.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a))
        ?? track.Artists.FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));

    /// <summary>Groups sessions, sums their active time and keeps the top five by <see cref="StatsCategoryHelper.RankByPlays"/>.</summary>
    private static List<TopItemDto> Rank<TKey>(IEnumerable<StatsSessionRecord> sessions, Func<StatsSessionRecord, TKey> key, Func<IGrouping<TKey, StatsSessionRecord>, TopItemDto> make, Func<Guid, int>? taste = null)
        where TKey : notnull =>
        sessions.GroupBy(key)
            .Select(g =>
            {
                var dto = make(g);
                dto.TotalSeconds = g.Sum(s => s.ActiveSeconds);
                dto.SessionCount = g.Count();
                return dto;
            })
            .RankByPlays(taste)
            .Take(5)
            .ToList();

    /// <inheritdoc />
    public async Task<StatsOperationResult<IReadOnlyList<LeaderboardEntryDto>>> GetLeaderboardAsync(User caller, int days, CancellationToken ct)
    {
        if (!_config.Current.EnableLeaderboard)
            return StatsOperationResult<IReadOnlyList<LeaderboardEntryDto>>.Forbidden("Leaderboard is disabled.");

        var span = Math.Clamp(days, 1, _config.Current.GetEffectiveMaxRangeDays());
        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var from = today.AddDays(-(span - 1));

        var prefs = await _store.GetAllPreferencesAsync(ct).ConfigureAwait(false);
        var optedInIds = prefs.Where(p => p.Value.ShowOnLeaderboard == true).Select(p => p.Key).ToHashSet();
        if (optedInIds.Count == 0) return StatsOperationResult<IReadOnlyList<LeaderboardEntryDto>>.Ok([]);

        var buckets = await _store.GetDailyBucketsAsync(null, from, today, ct).ConfigureAwait(false);
        var byUser = buckets.Where(b => optedInIds.Contains(b.UserId)).GroupBy(b => b.UserId);

        var entries = new List<LeaderboardEntryDto>();
        foreach (var group in byUser)
        {
            var u = _userManager.GetUserById(group.Key);
            if (u is null) continue;
            var activeDays = group.Where(b => b.TotalSeconds > 0)
                .Select(b => DateOnly.TryParseExact(b.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (DateOnly?)d : null)
                .Where(d => d.HasValue).Select(d => d!.Value);
            var (streak, _) = StatsCategoryHelper.ComputeStreaks(activeDays, today);
            entries.Add(new LeaderboardEntryDto
            {
                UserId = u.Id,
                UserName = u.Username,
                PrimaryImageTag = u.ProfileImage is not null ? u.Id.ToString("N")[..8] : null,
                TotalSeconds = group.Sum(b => b.TotalSeconds),
                CurrentStreakDays = streak,
                IsCurrentUser = u.Id == caller.Id
            });
        }

        var ranked = entries.OrderByDescending(e => e.TotalSeconds).ToList();
        for (var i = 0; i < ranked.Count; i++) ranked[i].Rank = i + 1;
        return StatsOperationResult<IReadOnlyList<LeaderboardEntryDto>>.Ok(ranked);
    }
}
