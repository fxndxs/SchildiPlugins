using Jellyfin.Plugin.SchildiStats.Configuration;

namespace Jellyfin.Plugin.SchildiStats.Services;

/// <summary>Provides access to live SchildiStats configuration.</summary>
public interface IStatsConfigurationProvider
{
    /// <summary>Gets active plugin configuration.</summary>
    PluginConfiguration Current { get; }

    /// <summary>Gets semantic version string.</summary>
    string PluginVersion { get; }
}

/// <summary>Default provider backed by <see cref="Plugin.Instance"/>.</summary>
public sealed class PluginStatsConfigurationProvider : IStatsConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Current => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public string PluginVersion => Plugin.Instance?.Version.ToString(3) ?? "2.0.0";
}
