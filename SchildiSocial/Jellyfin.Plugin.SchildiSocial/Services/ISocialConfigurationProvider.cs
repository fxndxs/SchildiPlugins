using Jellyfin.Plugin.SchildiSocial.Configuration;

namespace Jellyfin.Plugin.SchildiSocial.Services;

/// <summary>Provides access to live SchildiSocial configuration.</summary>
public interface ISocialConfigurationProvider
{
    /// <summary>Gets active plugin configuration.</summary>
    PluginConfiguration Current { get; }

    /// <summary>Gets semantic plugin version.</summary>
    string PluginVersion { get; }
}

/// <summary>Default provider backed by <see cref="Plugin.Instance"/>.</summary>
public sealed class PluginSocialConfigurationProvider : ISocialConfigurationProvider
{
    /// <inheritdoc />
    public PluginConfiguration Current => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public string PluginVersion => Plugin.Instance?.Version.ToString(3) ?? "2.0.0";
}
