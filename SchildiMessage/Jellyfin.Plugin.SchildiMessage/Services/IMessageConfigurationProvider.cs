using Jellyfin.Plugin.SchildiMessage.Configuration;

namespace Jellyfin.Plugin.SchildiMessage.Services;

/// <summary>
/// Provides access to the current plugin configuration and version (enabling unit testing without a running Jellyfin host).
/// </summary>
public interface IMessageConfigurationProvider
{
    /// <summary>
    /// Gets the current plugin configuration.
    /// </summary>
    PluginConfiguration Current { get; }

    /// <summary>
    /// Gets the current plugin version string.
    /// </summary>
    string PluginVersion { get; }
}

/// <summary>
/// Default configuration provider backed by <see cref="Plugin.Instance"/>.
/// </summary>
public sealed class PluginMessageConfigurationProvider : IMessageConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Current => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public string PluginVersion => Plugin.Instance?.Version.ToString(3) ?? "1.0.0";
}
