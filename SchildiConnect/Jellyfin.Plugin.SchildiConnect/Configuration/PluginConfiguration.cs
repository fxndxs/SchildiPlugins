using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SchildiConnect.Configuration;

/// <summary>
/// Server-wide configuration for the SchildiConnect plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets whether direct user-to-user recommendations are enabled.</summary>
    public bool EnableDirectMessages { get; set; } = true;

    /// <summary>Gets or sets whether short share links and QR bridges are enabled.</summary>
    public bool EnableShareLinks { get; set; } = true;

    /// <summary>Gets or sets whether movie-night voting and match-finder are enabled.</summary>
    public bool EnableVoting { get; set; } = true;

    /// <summary>Gets or sets whether media issue reporting is enabled.</summary>
    public bool EnableIssueReports { get; set; } = true;

    /// <summary>Gets or sets whether lightweight media requests are enabled (disable if using Seerr).</summary>
    public bool EnableMediaRequests { get; set; } = true;

    /// <summary>Gets or sets whether admin server announcements are enabled.</summary>
    public bool EnableAnnouncements { get; set; } = true;

    /// <summary>Gets or sets whether the bundled release radar feed is enabled.</summary>
    public bool EnableReleaseRadar { get; set; } = true;

    /// <summary>Gets or sets whether every newly added title stays hidden from ordinary users until its QR code is scanned.</summary>
    public bool LockNewItems { get; set; }

    /// <summary>Gets or sets the users who may see, lock, and unlock titles without being administrators.</summary>
    public Guid[] ReleaseManagerUserIds { get; set; } = [];

    /// <summary>Gets or sets whether native ISessionManager live notifications are pushed.</summary>
    public bool EnableLiveNotifications { get; set; } = true;

    /// <summary>Gets or sets whether users may override their own privacy preferences.</summary>
    public bool AllowUserPrivacyOverrides { get; set; } = true;

    /// <summary>Gets or sets the optional external public base URL used for share &amp; vote links.</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the optional Seerr address; Schildi apps pick it up via <c>/SchildiConnect/Info</c> so nobody has to type it.</summary>
    public string SeerrUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets an optional server-wide webhook/ntfy URL for release radar alerts.</summary>
    public string RadarWebhookUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets the maximum message/note text length (100–2000).</summary>
    public int MaxMessageLength { get; set; } = 500;

    /// <summary>Gets or sets the maximum recipients per direct send (1–50).</summary>
    public int MaxRecipientsPerSend { get; set; } = 10;

    /// <summary>Gets or sets the default expiration days for share links (0 = never, max 365).</summary>
    public int DefaultShareExpirationDays { get; set; } = 30;

    /// <summary>Gets or sets retention days for messages, radar events, and closed votes (7–365).</summary>
    public int RetentionDays { get; set; } = 90;

    /// <summary>Gets the clamped effective maximum message length.</summary>
    public int GetEffectiveMaxMessageLength() => Math.Clamp(MaxMessageLength, 100, 2000);

    /// <summary>Gets the clamped effective maximum recipient count per send.</summary>
    public int GetEffectiveMaxRecipients() => Math.Clamp(MaxRecipientsPerSend, 1, 50);

    /// <summary>Gets the clamped default share expiration days.</summary>
    public int GetEffectiveDefaultShareExpirationDays() => Math.Clamp(DefaultShareExpirationDays, 0, 365);

    /// <summary>Gets the clamped retention period in days.</summary>
    public int GetEffectiveRetentionDays() => Math.Clamp(RetentionDays, 7, 365);

    /// <summary>Returns the normalized public base URL without trailing slash, or null if invalid/empty.</summary>
    public string? GetNormalizedPublicBaseUrl() => NormalizeHttpUrl(PublicBaseUrl);

    /// <summary>Returns the normalized Seerr URL without trailing slash, or null if invalid/empty.</summary>
    public string? GetNormalizedSeerrUrl() => NormalizeHttpUrl(SeerrUrl);

    private static string? NormalizeHttpUrl(string? value)
    {
        var trimmed = (value ?? string.Empty).Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? trimmed
            : null;
    }
}
