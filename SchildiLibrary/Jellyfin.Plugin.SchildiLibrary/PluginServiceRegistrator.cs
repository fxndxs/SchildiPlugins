using Jellyfin.Plugin.SchildiLibrary.Services;
using Jellyfin.Plugin.SchildiLibrary.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SchildiLibrary;

/// <summary>Registers all modular SchildiLibrary stores, services, and hosted listeners with Jellyfin DI.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IPluginDataPathProvider, PluginDataPathProvider>();
        serviceCollection.AddSingleton<ILibraryConfigurationProvider, PluginLibraryConfigurationProvider>();

        serviceCollection.AddSingleton<IWatchlistStore, JsonWatchlistStore>();
        serviceCollection.AddSingleton<ICustomListStore, JsonCustomListStore>();
        serviceCollection.AddSingleton<ISyncStore, JsonSyncStore>();

        serviceCollection.AddSingleton<IWatchlistService, WatchlistService>();
        serviceCollection.AddSingleton<ISmartListEvaluator, SmartListEvaluator>();
        serviceCollection.AddSingleton<ICustomListService, CustomListService>();
        serviceCollection.AddSingleton<ISyncService, SyncService>();

        serviceCollection.AddHostedService<WatchlistAutoCleanHostedService>();
    }
}
