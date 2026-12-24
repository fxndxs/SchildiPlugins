using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiConnect.Configuration;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.SchildiConnect.Tests;

internal sealed class FakeTimeProvider(DateTimeOffset startUtc) : TimeProvider
{
    private DateTimeOffset _now = startUtc.ToUniversalTime();
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan delta) => _now = _now.Add(delta);
}

internal sealed class StaticConfigProvider(PluginConfiguration config, string version = "2.0.0") : IConnectConfigurationProvider
{
    public PluginConfiguration Current { get; set; } = config;
    public string PluginVersion { get; } = version;
    public void Save() { }
}

internal sealed class TempDataPathProvider : IPluginDataPathProvider, IDisposable
{
    public TempDataPathProvider()
    {
        DataDirectoryPath = Path.Combine(Path.GetTempPath(), $"schildi-connect-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(DataDirectoryPath);
    }

    public string DataDirectoryPath { get; }

    public void Dispose()
    {
        try { if (Directory.Exists(DataDirectoryPath)) Directory.Delete(DataDirectoryPath, true); }
        catch { }
    }
}

internal sealed class RecordingNotificationDispatcher : ILiveNotificationDispatcher
{
    public List<DirectMessageDto> Recommendations { get; } = [];
    public List<(Guid Recipient, string Header, string Text)> GenericNotifications { get; } = [];
    public List<(string Url, string Title, string Body)> Webhooks { get; } = [];

    public Task NotifyRecommendationAsync(DirectMessageDto message, CancellationToken ct)
    {
        Recommendations.Add(message);
        return Task.CompletedTask;
    }

    public Task NotifyUserAsync(Guid recipientUserId, Guid controllingUserId, string header, string text, IReadOnlyDictionary<string, string>? metadata, CancellationToken ct)
    {
        GenericNotifications.Add((recipientUserId, header, text));
        return Task.CompletedTask;
    }

    public Task SendWebhookAsync(string webhookUrl, string title, string message, CancellationToken ct)
    {
        Webhooks.Add((webhookUrl, title, message));
        return Task.CompletedTask;
    }
}

internal static class TestFactories
{
    public static User CreateUser(string name, bool isAdmin = false, bool isDisabled = false)
    {
        var user = new User(name, "default", "default");
        user.Permissions.Add(new Permission(PermissionKind.IsAdministrator, isAdmin));
        user.Permissions.Add(new Permission(PermissionKind.IsDisabled, isDisabled));
        user.Permissions.Add(new Permission(PermissionKind.IsHidden, false));
        return user;
    }

    public static Movie CreateMovie(string name, int year = 2014, long runtimeMinutes = 120, string? tmdbId = null, string[]? genres = null)
    {
        var movie = new Movie
        {
            Id = Guid.NewGuid(),
            Name = name,
            ProductionYear = year,
            RunTimeTicks = TimeSpan.FromMinutes(runtimeMinutes).Ticks,
            Genres = genres ?? ["Sci-Fi"],
            Path = $"/media/movies/{name}.mkv"
        };
        if (!string.IsNullOrEmpty(tmdbId))
        {
            movie.ProviderIds["Tmdb"] = tmdbId;
        }
        return movie;
    }

    public static Episode CreateEpisode(string seriesName, Guid seriesId, int season, int episode, string name) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        SeriesName = seriesName,
        SeriesId = seriesId,
        ParentIndexNumber = season,
        IndexNumber = episode,
        RunTimeTicks = TimeSpan.FromMinutes(45).Ticks
    };
}
