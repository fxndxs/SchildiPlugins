using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Category classification, breakdown accumulation, and streak calculations.</summary>
internal static class StatsCategoryHelper
{
    public static bool IsAdmin(User user) => user.HasPermission(PermissionKind.IsAdministrator);

    public static string ClassifyKind(BaseItem item) => ClassifyKind(item.GetBaseItemKind());

    /// <summary>Same classification for a type name as other plugins store it (e.g. Playback Reporting).</summary>
    public static string ClassifyKind(string kind) =>
        Enum.TryParse<BaseItemKind>(kind, ignoreCase: true, out var parsed) ? ClassifyKind(parsed) : "Other";

    public static string ClassifyKind(BaseItemKind kind) => kind switch
    {
        BaseItemKind.Movie => "Movie",
        BaseItemKind.Episode => "Episode",
        BaseItemKind.Audio or BaseItemKind.AudioBook or BaseItemKind.MusicVideo => "Audio",
        BaseItemKind.Book => "Book",
        _ => "Other"
    };

    /// <summary>Full viewings of a movie (what it ranks by), episodes watched of a series (shown only), null for everything else.</summary>
    public static int? Plays(string itemType, IEnumerable<StatsSessionRecord> sessions, Func<Guid, long?> runTimeTicks) => itemType switch
    {
        // ponytail: ohne Laufzeit zählt jeder angefangene Film einmal.
        "Movie" => runTimeTicks(sessions.First().ItemId) is > 0 and var ticks
            ? sessions.GroupBy(s => s.UserId).Sum(u => Viewings(u, TimeSpan.FromTicks(ticks).TotalSeconds))
            : 1,
        "Series" => sessions.Select(s => (s.UserId, s.ItemId)).Distinct().Count(),
        _ => null
    };

    /// <summary>
    /// Full viewings of one movie by one user. Watch time is not position: credits, faster playback and skipped logos
    /// keep a whole viewing below the runtime. A sitting that reached the end (Jellyfin's played-to-completion) or lasted
    /// two thirds of the runtime closes a viewing, if half the runtime came together since the last one (watching only the
    /// ending again does not count). Bites without such a sitting count together from two thirds of the runtime.
    /// </summary>
    internal static int Viewings(IEnumerable<StatsSessionRecord> sessions, double runtimeSeconds)
    {
        const double Viewing = 2.0 / 3;
        var plays = 0;
        var open = 0.0;
        foreach (var s in sessions.OrderBy(s => s.StartedAtUtc))
        {
            var share = s.ActiveSeconds / runtimeSeconds;
            open += share;
            if ((s.ReachedEnd || share >= Viewing) && open >= 0.5)
            {
                // Was sich vorher ohne Abschluss angesammelt hat (alter Verlauf in Häppchen), zählt mit.
                plays += Math.Max(1, (int)(open + 1 - Viewing));
                open = 0;
            }
        }

        // ponytail: zweimal bis zum Abspann bei 1,5× (je ~60 % Zeit) ergibt im alten Verlauf ohne Ende-Merker nur eine Sichtung.
        return plays + (int)(open + 1 - Viewing);
    }

    /// <summary>
    /// Movies by full viewings, everything else (series included) by time. A tie goes to the user's taste
    /// (<paramref name="taste"/>, higher first), then to the movie watched in fewer sittings, then to more time.
    /// Series rank by time, not episodes: episode counts let a few short cartoons beat hours of drama.
    /// </summary>
    public static IEnumerable<TopItemDto> RankByPlays(this IEnumerable<TopItemDto> items, Func<Guid, int>? taste = null) =>
        // ponytail: ein Schlüssel mit zwei Einheiten (Sichtungen/Sekunden) – die Listen werden je Art getrennt, nie gemischt gelesen.
        items.OrderByDescending(x => x.ItemType == "Movie" ? x.Plays ?? 0 : x.TotalSeconds)
            .ThenByDescending(x => taste?.Invoke(x.ItemId) ?? 0)
            .ThenBy(x => x.ItemType == "Movie" ? x.SessionCount : 0)
            .ThenByDescending(x => x.TotalSeconds);

    public static void AddToBreakdown(StatsBreakdownDto target, string itemType, long seconds)
    {
        if (seconds <= 0) return;
        switch (itemType)
        {
            case "Movie": target.MovieSeconds += seconds; break;
            case "Episode" or "Series": target.SeriesSeconds += seconds; break;
            case "Audio" or "AudioBook": target.AudioSeconds += seconds; break;
            case "Book": target.BookSeconds += seconds; break;
            default: target.OtherSeconds += seconds; break;
        }
    }

    public static void AddToDaily(StatsDailyDto target, string itemType, long seconds)
    {
        if (seconds <= 0) return;
        target.TotalSeconds += seconds;
        switch (itemType)
        {
            case "Movie": target.MovieSeconds += seconds; break;
            case "Episode" or "Series": target.SeriesSeconds += seconds; break;
            case "Audio" or "AudioBook": target.AudioSeconds += seconds; break;
            case "Book": target.BookSeconds += seconds; break;
            default: target.OtherSeconds += seconds; break;
        }
    }

    public static (int CurrentStreak, int LongestStreak) ComputeStreaks(IEnumerable<DateOnly> activeDates, DateOnly referenceToday)
    {
        var sorted = activeDates.Distinct().OrderBy(d => d).ToList();
        if (sorted.Count == 0) return (0, 0);

        var longest = 1;
        var run = 1;
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].DayNumber - sorted[i - 1].DayNumber == 1)
            {
                run++;
                if (run > longest) longest = run;
            }
            else
            {
                run = 1;
            }
        }

        // Current streak counts backwards from today or yesterday
        var set = sorted.ToHashSet();
        var cursor = set.Contains(referenceToday) ? referenceToday : referenceToday.AddDays(-1);
        var current = 0;
        while (set.Contains(cursor))
        {
            current++;
            cursor = cursor.AddDays(-1);
        }

        return (current, longest);
    }
}
