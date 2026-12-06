using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SchildiWatchtime.Configuration;

/// <summary>
/// Server-wide configuration for the SchildiWatchtime plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether live playback watch time tracking is enabled.
    /// </summary>
    public bool EnableTracking { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether additional users attached to a shared Jellyfin session are also credited.
    /// </summary>
    public bool TrackAdditionalUsers { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether users with Jellyfin's IsHidden permission are excluded from tracking.
    /// Disabled users are always excluded.
    /// </summary>
    public bool ExcludeHiddenUsers { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether individual users may pause tracking for their own account via the API.
    /// </summary>
    public bool AllowUserPrivacyOverrides { get; set; } = true;

    /// <summary>
    /// Gets or sets the minimum active playback duration in seconds required before a session is recorded.
    /// Helps ignore accidental taps and short previews.
    /// </summary>
    public int MinPlaybackSeconds { get; set; } = 5;

    /// <summary>
    /// Gets or sets the maximum elapsed wall-clock seconds credited for a single progress check-in interval.
    /// Prevents sleeping devices or dropped connections from inflating watch time.
    /// </summary>
    public int MaxProgressGapSeconds { get; set; } = 60;

    /// <summary>
    /// Gets or sets the timeout in seconds after which an inactive playback tracker without check-ins is closed.
    /// </summary>
    public int SessionTimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// Gets or sets how many days of detailed session records are retained (0 = keep indefinitely).
    /// Aggregated daily buckets are always preserved.
    /// </summary>
    public int SessionRetentionDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets the maximum number of days a client may request in a single report call.
    /// </summary>
    public int MaxRangeDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets a comma-separated list of Jellyfin <c>BaseItemKind</c> names excluded from tracking (e.g. <c>Trailer</c>).
    /// </summary>
    public string ExcludedItemTypes { get; set; } = "Trailer";

    /// <summary>
    /// Returns the effective minimum playback duration clamped to a safe range.
    /// </summary>
    /// <returns>Clamped minimum playback duration in seconds.</returns>
    public int GetEffectiveMinPlaybackSeconds() => Math.Clamp(MinPlaybackSeconds, 0, 300);

    /// <summary>
    /// Returns the effective maximum progress gap clamped to a safe range.
    /// </summary>
    /// <returns>Clamped maximum progress gap in seconds.</returns>
    public int GetEffectiveMaxProgressGapSeconds() => Math.Clamp(MaxProgressGapSeconds, 15, 300);

    /// <summary>
    /// Returns the effective stale-session timeout clamped to a safe range.
    /// </summary>
    /// <returns>Clamped session timeout in seconds.</returns>
    public int GetEffectiveSessionTimeoutSeconds() => Math.Clamp(SessionTimeoutSeconds, 30, 600);

    /// <summary>
    /// Returns the effective session retention days (0 = unlimited).
    /// </summary>
    /// <returns>Clamped retention period in days.</returns>
    public int GetEffectiveSessionRetentionDays() => SessionRetentionDays <= 0 ? 0 : Math.Clamp(SessionRetentionDays, 7, 3650);

    /// <summary>
    /// Returns the effective maximum report range in days.
    /// </summary>
    /// <returns>Clamped maximum range in days.</returns>
    public int GetEffectiveMaxRangeDays() => Math.Clamp(MaxRangeDays, 7, 1095);

    /// <summary>
    /// Parses <see cref="ExcludedItemTypes"/> into a case-insensitive set of item type names.
    /// </summary>
    /// <returns>Set of excluded <c>BaseItemKind</c> names.</returns>
    public HashSet<string> GetExcludedItemTypeSet()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(ExcludedItemTypes))
        {
            return result;
        }

        foreach (var token in ExcludedItemTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            result.Add(token);
        }

        return result;
    }
}
