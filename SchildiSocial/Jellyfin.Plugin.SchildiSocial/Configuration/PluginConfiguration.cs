using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SchildiSocial.Configuration;

/// <summary>Server-wide configuration for SchildiSocial.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets whether native favorites are shared by default.</summary>
    public bool ShareFavoritesByDefault { get; set; } = true;

    /// <summary>Gets or sets whether native likes are shared by default.</summary>
    public bool ShareLikesByDefault { get; set; } = true;

    /// <summary>Gets or sets whether native dislikes are shared by default.</summary>
    public bool ShareDislikesByDefault { get; set; }

    /// <summary>Gets or sets whether item comments are enabled.</summary>
    public bool EnableComments { get; set; } = true;

    /// <summary>Gets or sets whether scene moments, post-credits hints, and chapter overlays are enabled.</summary>
    public bool EnableMoments { get; set; } = true;

    /// <summary>Gets or sets whether shared book-club quotes are enabled.</summary>
    public bool EnableBookQuotes { get; set; } = true;

    /// <summary>Gets or sets whether users may override their own sharing preferences.</summary>
    public bool AllowUserPrivacyOverrides { get; set; } = true;

    /// <summary>Gets or sets whether hidden/disabled users are excluded from social aggregation.</summary>
    public bool ExcludeHiddenUsers { get; set; } = true;

    /// <summary>Gets or sets maximum comment/note length (100–2000).</summary>
    public int MaxCommentLength { get; set; } = 500;

    /// <summary>Gets or sets maximum batch item query size (10–250).</summary>
    public int MaxBatchSize { get; set; } = 100;

    /// <summary>Gets clamped effective max comment length.</summary>
    public int GetEffectiveMaxCommentLength() => Math.Clamp(MaxCommentLength, 100, 2000);

    /// <summary>Gets clamped effective max batch size.</summary>
    public int GetEffectiveMaxBatchSize() => Math.Clamp(MaxBatchSize, 10, 250);
}
