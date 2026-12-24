using Jellyfin.Plugin.SchildiConnect.Configuration;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>Provides access to live SchildiConnect configuration and version metadata.</summary>
public interface IConnectConfigurationProvider
{
    /// <summary>Gets the active configuration snapshot.</summary>
    PluginConfiguration Current { get; }

    /// <summary>Gets the plugin semantic version string.</summary>
    string PluginVersion { get; }

    /// <summary>Writes changes made to <see cref="Current"/> to disk.</summary>
    void Save();
}

/// <summary>Default configuration provider backed by <see cref="Plugin.Instance"/>.</summary>
public sealed class PluginConnectConfigurationProvider : IConnectConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Current => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public string PluginVersion => Plugin.Instance?.Version.ToString(3) ?? "2.0.0";

    /// <inheritdoc />
    public void Save() => Plugin.Instance?.SaveConfiguration();
}
