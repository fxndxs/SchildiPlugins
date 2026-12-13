namespace Jellyfin.Plugin.SchildiConnect.Storage;

/// <summary>Provides the filesystem directory where SchildiConnect persists its JSON files.</summary>
public interface IPluginDataPathProvider
{
    /// <summary>Gets the absolute path to the plugin data directory.</summary>
    string DataDirectoryPath { get; }
}

/// <summary>Default path provider backed by Jellyfin's plugin data folder path.</summary>
public sealed class PluginDataPathProvider : IPluginDataPathProvider
{
    /// <inheritdoc />
    public string DataDirectoryPath =>
        Plugin.Instance?.DataFolderPath
        ?? Path.Combine(Path.GetTempPath(), "SchildiConnect");
}
