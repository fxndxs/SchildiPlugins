using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SchildiRating.Configuration;

/// <summary>
/// Server-wide configuration for the SchildiRating plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets a value indicating whether users' native Jellyfin favorites are shared by default.
    /// </summary>
    public bool ShareFavoritesByDefault { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether users' native Jellyfin likes (thumbs up) are shared by default.
    /// </summary>
    public bool ShareLikesByDefault { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether users' native Jellyfin dislikes (thumbs down) are shared by default.
    /// </summary>
    public bool ShareDislikesByDefault { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether user comments on items are enabled.
    /// </summary>
    public bool EnableComments { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether individual users may override the server sharing defaults via the API.
    /// </summary>
    public bool AllowUserPrivacyOverrides { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether users marked with Jellyfin's IsHidden permission should be excluded from shared reactions.
    /// Defaults to false because many servers hide users from the public login screen.
    /// </summary>
    public bool ExcludeHiddenUsers { get; set; } = false;

    /// <summary>
    /// Gets or sets the maximum allowed character length for a comment.
    /// </summary>
    public int MaxCommentLength { get; set; } = 1000;

    /// <summary>
    /// Gets or sets the maximum number of items accepted in a single batch query.
    /// </summary>
    public int MaxBatchSize { get; set; } = 100;

    /// <summary>
    /// Returns the effective max comment length clamped to a safe range.
    /// </summary>
    /// <returns>Clamped maximum comment length.</returns>
    public int GetEffectiveMaxCommentLength() => Math.Clamp(MaxCommentLength, 50, 10000);

    /// <summary>
    /// Returns the effective max batch size clamped to a safe range.
    /// </summary>
    /// <returns>Clamped maximum batch size.</returns>
    public int GetEffectiveMaxBatchSize() => Math.Clamp(MaxBatchSize, 1, 200);
}
