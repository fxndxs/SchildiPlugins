namespace Jellyfin.Plugin.SchildiSocial.Storage;

/// <summary>Provides the filesystem directory where SchildiSocial persists its JSON files.</summary>
public interface IPluginDataPathProvider
{
    /// <summary>Gets the absolute data folder path.</summary>
    string DataDirectoryPath { get; }
}

/// <summary>Default path provider backed by Jellyfin's plugin data folder path.</summary>
public sealed class PluginDataPathProvider : IPluginDataPathProvider
{
    /// <inheritdoc />
    public string DataDirectoryPath =>
        Plugin.Instance?.DataFolderPath
        ?? Path.Combine(Path.GetTempPath(), "SchildiSocial");
}
