using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiMessage.Configuration;
using Jellyfin.Plugin.SchildiMessage.Models;
using Jellyfin.Plugin.SchildiMessage.Services;
using Jellyfin.Plugin.SchildiMessage.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.SchildiMessage.Tests;

internal sealed class FakeTimeProvider(DateTimeOffset startUtc) : TimeProvider
{
    private DateTimeOffset _nowUtc = startUtc.ToUniversalTime();

    public override DateTimeOffset GetUtcNow() => _nowUtc;

    public void Advance(TimeSpan delta) => _nowUtc = _nowUtc.Add(delta);

    public void SetUtcNow(DateTimeOffset value) => _nowUtc = value.ToUniversalTime();
}

internal sealed class StaticConfigProvider(PluginConfiguration config, string version = "1.0.0") : IMessageConfigurationProvider
{
    public PluginConfiguration Current { get; set; } = config;

    public string PluginVersion { get; } = version;
}

internal sealed class TempDataPathProvider : IPluginDataPathProvider, IDisposable
{
    public TempDataPathProvider()
    {
        DataDirectoryPath = Path.Combine(Path.GetTempPath(), $"schildi-message-tests-{Guid.NewGuid():N}");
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
            // Ignore temp cleanup errors.
        }
    }
}

internal sealed class RecordingNotificationDispatcher : ILiveNotificationDispatcher
{
    public List<DirectMessageDto> SentNotifications { get; } = [];

    public Task NotifyRecommendationAsync(DirectMessageDto message, CancellationToken cancellationToken)
    {
        SentNotifications.Add(message);
        return Task.CompletedTask;
    }
}

internal static class TestFactories
{
    public static User CreateUser(string name, bool isAdmin = false, bool isDisabled = false, bool isHidden = false)
    {
        var user = new User(name, "default", "default");
        user.Permissions.Add(new Permission(PermissionKind.IsAdministrator, isAdmin));
        user.Permissions.Add(new Permission(PermissionKind.IsDisabled, isDisabled));
        user.Permissions.Add(new Permission(PermissionKind.IsHidden, isHidden));
        return user;
    }

    public static Movie CreateMovie(string name, int year = 2014, long runtimeMinutes = 120) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        ProductionYear = year,
        RunTimeTicks = TimeSpan.FromMinutes(runtimeMinutes).Ticks
    };

    public static Episode CreateEpisode(
        string seriesName,
        Guid seriesId,
        int seasonNumber,
        int episodeNumber,
        string episodeName,
        long runtimeMinutes = 45) => new()
    {
        Id = Guid.NewGuid(),
        Name = episodeName,
        SeriesName = seriesName,
        SeriesId = seriesId,
        ParentIndexNumber = seasonNumber,
        IndexNumber = episodeNumber,
        RunTimeTicks = TimeSpan.FromMinutes(runtimeMinutes).Ticks
    };
}
