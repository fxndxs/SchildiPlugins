using Jellyfin.Plugin.SchildiWatchtime.Services;
using Jellyfin.Plugin.SchildiWatchtime.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SchildiWatchtime;

/// <summary>
/// Registers SchildiWatchtime services and the native session tracker with Jellyfin's dependency injection container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IWatchtimeConfigurationProvider, PluginWatchtimeConfigurationProvider>();
        serviceCollection.AddSingleton<IPluginDataPathProvider, PluginDataPathProvider>();
        serviceCollection.AddSingleton<IWatchtimeStore, JsonWatchtimeStore>();
        serviceCollection.AddSingleton<IWatchtimePreferencesStore, JsonWatchtimePreferencesStore>();
        serviceCollection.AddSingleton<PlaybackWatchtimeTracker>();
        serviceCollection.AddSingleton<ILiveWatchtimeProvider>(sp => sp.GetRequiredService<PlaybackWatchtimeTracker>());
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<PlaybackWatchtimeTracker>());
        serviceCollection.AddScoped<IWatchtimeService, WatchtimeService>();
    }
}
