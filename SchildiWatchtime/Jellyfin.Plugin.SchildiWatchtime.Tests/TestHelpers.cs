using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiWatchtime.Configuration;
using Jellyfin.Plugin.SchildiWatchtime.Services;
using Jellyfin.Plugin.SchildiWatchtime.Storage;

namespace Jellyfin.Plugin.SchildiWatchtime.Tests;

internal sealed class FakeTimeProvider(DateTimeOffset startUtc) : TimeProvider
{
    private DateTimeOffset _nowUtc = startUtc.ToUniversalTime();

    public override DateTimeOffset GetUtcNow() => _nowUtc;

    public void Advance(TimeSpan delta) => _nowUtc = _nowUtc.Add(delta);

    public void SetUtcNow(DateTimeOffset value) => _nowUtc = value.ToUniversalTime();
}

internal sealed class StaticConfigProvider(PluginConfiguration config, string version = "1.0.0") : IWatchtimeConfigurationProvider
{
    public PluginConfiguration Current { get; set; } = config;

    public string PluginVersion { get; } = version;
}

internal sealed class TempDataPathProvider : IPluginDataPathProvider, IDisposable
{
    public TempDataPathProvider()
    {
        DataDirectoryPath = Path.Combine(Path.GetTempPath(), $"schildi-watchtime-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(DataDirectoryPath);
    }

    public string DataDirectoryPath { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(DataDirectoryPath))
            {
                Directory.Delete(DataDirectoryPath, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup errors on temp folder.
        }
    }
}

internal sealed class StubLiveWatchtimeProvider : ILiveWatchtimeProvider
{
    public List<DailyWatchtimeDelta> Deltas { get; } = [];

    public IReadOnlyList<DailyWatchtimeDelta> GetUnflushedDeltas(Guid userId) =>
        Deltas.Where(d => d.UserId == userId).ToList();
}

internal static class UserFactory
{
    public static User CreateUser(string name, bool isAdmin = false, bool isDisabled = false, bool isHidden = false)
    {
        var user = new User(name, "default", "default");
        user.Permissions.Add(new Permission(PermissionKind.IsAdministrator, isAdmin));
        user.Permissions.Add(new Permission(PermissionKind.IsDisabled, isDisabled));
        user.Permissions.Add(new Permission(PermissionKind.IsHidden, isHidden));
        return user;
    }
}
