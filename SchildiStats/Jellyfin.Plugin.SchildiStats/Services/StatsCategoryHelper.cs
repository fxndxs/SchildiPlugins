using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiStats.Models;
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
