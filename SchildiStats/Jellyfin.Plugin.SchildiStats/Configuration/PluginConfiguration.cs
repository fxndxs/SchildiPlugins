using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SchildiStats.Configuration;

/// <summary>Server-wide configuration for SchildiStats.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    // 100 Jahre gelten als „ohne Grenze“; der Deckel schützt nur DateTimeOffset.AddDays vor dem Überlauf.
    private const int NoLimitDays = 36500;

    /// <summary>Gets or sets whether live playback watch-time tracking is enabled.</summary>
    public bool EnableTracking { get; set; } = true;

    /// <summary>Gets or sets whether SchildiBooks reading session reporting is enabled.</summary>
    public bool EnableReadingTime { get; set; } = true;

    /// <summary>Gets or sets whether yearly/monthly Wrapped recaps are enabled.</summary>
    public bool EnableWrapped { get; set; } = true;

    /// <summary>Gets or sets whether the opt-in server leaderboard is enabled.</summary>
    public bool EnableLeaderboard { get; set; } = true;

    /// <summary>Gets or sets whether optional per-user daily minute quotas are enabled.</summary>
    public bool EnableQuotas { get; set; } = true;

    /// <summary>Gets or sets whether additional co-watching users on a session are credited.</summary>
    public bool TrackAdditionalUsers { get; set; } = true;

    /// <summary>Gets or sets whether users may override their tracking &amp; leaderboard privacy settings.</summary>
    public bool AllowUserPrivacyOverrides { get; set; } = true;

    /// <summary>Gets or sets minimum active playback seconds before persisting a session (5–300).</summary>
    public int MinPlaybackSeconds { get; set; } = 15;

    /// <summary>Gets or sets maximum reportable range in days (at least 7, 0 = no limit).</summary>
    public int MaxRangeDays { get; set; }

    /// <summary>Gets or sets session history retention in days (at least 30, 0 = keep forever).</summary>
    public int SessionRetentionDays { get; set; }

    /// <summary>Gets or sets whether <see cref="ApplyNoLimitDefaults"/> already ran for this configuration.</summary>
    public bool NoLimitDefaultsApplied { get; set; }

    /// <summary>Gets or sets stale-session timeout in seconds (60–1800).</summary>
    public int StaleSessionTimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// Switches an existing configuration still on the old defaults (365 / 730 days) to "no limit", once.
    /// ponytail: a deliberately chosen 365 or 730 is switched too; it can simply be set again afterwards.
    /// </summary>
    /// <returns>True when the configuration changed and needs saving.</returns>
    public bool ApplyNoLimitDefaults()
    {
        if (NoLimitDefaultsApplied) return false;
        if (MaxRangeDays == 365) MaxRangeDays = 0;
        if (SessionRetentionDays == 730) SessionRetentionDays = 0;
        return NoLimitDefaultsApplied = true;
    }

    /// <summary>Gets clamped effective minimum playback seconds.</summary>
    public int GetEffectiveMinPlaybackSeconds() => Math.Clamp(MinPlaybackSeconds, 5, 300);

    /// <summary>Gets clamped effective max range in days.</summary>
    public int GetEffectiveMaxRangeDays() => MaxRangeDays <= 0 ? NoLimitDays : Math.Clamp(MaxRangeDays, 7, NoLimitDays);

    /// <summary>Gets clamped effective session retention in days.</summary>
    public int GetEffectiveRetentionDays() => SessionRetentionDays <= 0 ? NoLimitDays : Math.Clamp(SessionRetentionDays, 30, NoLimitDays);

    /// <summary>Gets clamped stale-session timeout in seconds.</summary>
    public int GetEffectiveStaleTimeoutSeconds() => Math.Clamp(StaleSessionTimeoutSeconds, 60, 1800);
}
