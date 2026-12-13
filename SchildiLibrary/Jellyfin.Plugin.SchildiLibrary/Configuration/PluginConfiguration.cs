using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SchildiLibrary.Configuration;

/// <summary>Server-wide configuration for SchildiLibrary.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets whether dedicated per-user watchlists are enabled.</summary>
    public bool EnableWatchlist { get; set; } = true;

    /// <summary>Gets or sets whether watched items are automatically removed from the user's watchlist.</summary>
    public bool AutoRemovePlayedFromWatchlist { get; set; } = true;

    /// <summary>Gets or sets whether synchronized timelines and custom/collaborative lists are enabled.</summary>
    public bool EnableLists { get; set; } = true;

    /// <summary>Gets or sets whether dynamic rule-based smart lists are enabled.</summary>
    public bool EnableSmartLists { get; set; } = true;

    /// <summary>Gets or sets whether SchildiBooks highlights sync and Markdown export are enabled.</summary>
    public bool EnableBookSync { get; set; } = true;

    /// <summary>Gets or sets whether cross-device profile namespace sync (trackMemory, layouts, presets) is enabled.</summary>
    public bool EnableProfileSync { get; set; } = true;

    /// <summary>Gets or sets maximum lists per user (5–200).</summary>
    public int MaxListsPerUser { get; set; } = 50;

    /// <summary>Gets or sets maximum entries per list (20–500).</summary>
    public int MaxEntriesPerList { get; set; } = 250;

    /// <summary>Gets or sets maximum namespace payload size in kilobytes (16–2048).</summary>
    public int MaxNamespacePayloadKb { get; set; } = 512;

    /// <summary>Gets clamped max lists per user.</summary>
    public int GetEffectiveMaxLists() => Math.Clamp(MaxListsPerUser, 5, 200);

    /// <summary>Gets clamped max entries per list.</summary>
    public int GetEffectiveMaxEntries() => Math.Clamp(MaxEntriesPerList, 20, 500);

    /// <summary>Gets clamped max namespace payload in bytes.</summary>
    public int GetEffectiveMaxNamespaceBytes() => Math.Clamp(MaxNamespacePayloadKb, 16, 2048) * 1024;
}
