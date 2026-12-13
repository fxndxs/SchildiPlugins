using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SchildiMessage.Configuration;

/// <summary>
/// Server-wide configuration for the SchildiMessage plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether direct media recommendations between server users are enabled.
    /// </summary>
    public bool EnableDirectMessages { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether short share links and the HTML bridge (<c>/SchildiMessage/s/{code}</c>) are enabled.
    /// </summary>
    public bool EnableShareLinks { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether new recommendations also trigger a live native Jellyfin
    /// <c>DisplayMessage</c> notification on the recipient's active sessions via <c>ISessionManager</c>.
    /// </summary>
    public bool SendLiveSessionNotifications { get; set; } = true;

    /// <summary>
    /// Gets or sets an optional public base URL (for example <c>https://jellyfin.example.com</c>) used when composing
    /// share links and QR codes so links remain reachable outside the sender's local network.
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether individual users may override their receive and live-notification preferences.
    /// </summary>
    public bool AllowUserPrivacyOverrides { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether accounts hidden from the login screen (<c>IsHidden</c>) are excluded
    /// from the recipient picker. Disabled accounts are always excluded.
    /// </summary>
    public bool ExcludeHiddenUsers { get; set; }

    /// <summary>
    /// Gets or sets the maximum allowed character length for optional recommendation notes (50–2000).
    /// </summary>
    public int MaxMessageLength { get; set; } = 500;

    /// <summary>
    /// Gets or sets the maximum number of recipients allowed in a single send request (1–50).
    /// </summary>
    public int MaxRecipientsPerSend { get; set; } = 10;

    /// <summary>
    /// Gets or sets the default share-link expiration in days (0 = never expires, max 365).
    /// </summary>
    public int DefaultShareExpirationDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets the maximum number of active share links per user (1–500).
    /// </summary>
    public int MaxActiveSharesPerUser { get; set; } = 100;

    /// <summary>
    /// Gets or sets how many days direct messages are retained before scheduled cleanup (0 = unlimited, max 3650).
    /// </summary>
    public int MessageRetentionDays { get; set; } = 90;

    /// <summary>
    /// Returns the effective clamped maximum message length.
    /// </summary>
    public int GetEffectiveMaxMessageLength() => Math.Clamp(MaxMessageLength, 50, 2000);

    /// <summary>
    /// Returns the effective clamped maximum recipients per send request.
    /// </summary>
    public int GetEffectiveMaxRecipientsPerSend() => Math.Clamp(MaxRecipientsPerSend, 1, 50);

    /// <summary>
    /// Returns the effective clamped default share expiration in days (0 = unlimited).
    /// </summary>
    public int GetEffectiveDefaultShareExpirationDays() => Math.Clamp(DefaultShareExpirationDays, 0, 365);

    /// <summary>
    /// Returns the effective clamped maximum active shares per user.
    /// </summary>
    public int GetEffectiveMaxActiveSharesPerUser() => Math.Clamp(MaxActiveSharesPerUser, 1, 500);

    /// <summary>
    /// Returns the effective clamped message retention period in days (0 = unlimited).
    /// </summary>
    public int GetEffectiveMessageRetentionDays() => Math.Clamp(MessageRetentionDays, 0, 3650);

    /// <summary>
    /// Returns a normalized public base URL (without trailing slash) or <see langword="null"/> if unset or invalid.
    /// </summary>
    public string? GetNormalizedPublicBaseUrl()
    {
        if (string.IsNullOrWhiteSpace(PublicBaseUrl))
        {
            return null;
        }

        var trimmed = PublicBaseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return trimmed;
    }
}
