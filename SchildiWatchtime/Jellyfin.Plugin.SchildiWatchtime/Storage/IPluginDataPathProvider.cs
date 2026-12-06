using MediaBrowser.Common.Configuration;

namespace Jellyfin.Plugin.SchildiWatchtime.Storage;

/// <summary>
/// Provides the directory path where SchildiWatchtime persists its data files.
/// </summary>
public interface IPluginDataPathProvider
{
    /// <summary>
    /// Gets the plugin's persistent data directory path.
    /// </summary>
    string DataDirectoryPath { get; }
}

/// <summary>
/// Default implementation backed by Jellyfin's official plugin data folder path.
/// </summary>
public sealed class PluginDataPathProvider : IPluginDataPathProvider
{
    private readonly IApplicationPaths _applicationPaths;

    /// <summary>
    /// Initializes a new instance of the <see cref="PluginDataPathProvider"/> class.
    /// </summary>
    /// <param name="applicationPaths">Jellyfin application paths.</param>
    public PluginDataPathProvider(IApplicationPaths applicationPaths)
    {
        _applicationPaths = applicationPaths;
    }

    /// <inheritdoc />
    public string DataDirectoryPath =>
        Plugin.Instance?.DataFolderPath
        ?? Path.Combine(_applicationPaths.PluginConfigurationsPath, "SchildiWatchtime");
}
