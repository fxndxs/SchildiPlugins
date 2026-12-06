using Jellyfin.Plugin.SchildiRating.Configuration;

namespace Jellyfin.Plugin.SchildiRating.Services;

/// <summary>
/// Provides access to the current plugin configuration.
/// </summary>
public interface ISocialConfigurationProvider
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
public sealed class PluginSocialConfigurationProvider : ISocialConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Current => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public string PluginVersion =>
        Plugin.Instance?.Version.ToString(3)
        ?? typeof(Plugin).Assembly.GetName().Version?.ToString(3)
        ?? "1.0.0";
}
