using Jellyfin.Plugin.SchildiWatchtime.Configuration;

namespace Jellyfin.Plugin.SchildiWatchtime.Services;

/// <summary>
/// Provides access to the current SchildiWatchtime plugin configuration.
/// </summary>
public interface IWatchtimeConfigurationProvider
{
    /// <summary>
    /// Gets the current plugin configuration.
    /// </summary>
    PluginConfiguration Current { get; }

    /// <summary>
    /// Gets the plugin version string.
    /// </summary>
    string PluginVersion { get; }
}

/// <summary>
/// Default configuration provider backed by <see cref="Plugin.Instance"/>.
/// </summary>
public sealed class PluginWatchtimeConfigurationProvider : IWatchtimeConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Current => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public string PluginVersion =>
        Plugin.Instance?.Version.ToString(3)
        ?? typeof(Plugin).Assembly.GetName().Version?.ToString(3)
        ?? "1.0.0";
}
