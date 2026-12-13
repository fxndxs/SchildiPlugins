using Jellyfin.Plugin.SchildiLibrary.Configuration;

namespace Jellyfin.Plugin.SchildiLibrary.Services;

/// <summary>Provides access to live SchildiLibrary configuration.</summary>
public interface ILibraryConfigurationProvider
{
    /// <summary>Gets active plugin configuration.</summary>
    PluginConfiguration Current { get; }

    /// <summary>Gets semantic version string.</summary>
    string PluginVersion { get; }
}

/// <summary>Default provider backed by <see cref="Plugin.Instance"/>.</summary>
public sealed class PluginLibraryConfigurationProvider : ILibraryConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Current => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public string PluginVersion => Plugin.Instance?.Version.ToString(3) ?? "1.0.0";
}
