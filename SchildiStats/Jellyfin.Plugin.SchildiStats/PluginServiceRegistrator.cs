using Jellyfin.Plugin.SchildiStats.Services;
using Jellyfin.Plugin.SchildiStats.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SchildiStats;

/// <summary>Registers all modular SchildiStats stores, tracker, and services with Jellyfin DI.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IPluginDataPathProvider, PluginDataPathProvider>();
        serviceCollection.AddSingleton<IStatsConfigurationProvider, PluginStatsConfigurationProvider>();

        serviceCollection.AddSingleton<IStatsStore, JsonStatsStore>();
        serviceCollection.AddSingleton<IQuotaStore, JsonQuotaStore>();

        serviceCollection.AddSingleton<PlaybackSessionTracker>();
        serviceCollection.AddSingleton<ILiveWatchtimeProvider>(sp => sp.GetRequiredService<PlaybackSessionTracker>());
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<PlaybackSessionTracker>());

        serviceCollection.AddSingleton<IStatsReportService, StatsReportService>();
        serviceCollection.AddSingleton<IWrappedService, WrappedService>();
        serviceCollection.AddSingleton<IServerYearService, ServerYearService>();
        serviceCollection.AddSingleton<IQuotaService, QuotaService>();
        serviceCollection.AddSingleton<PlaybackReportingImporter>();
        serviceCollection.AddSingleton<JellyfinPlayedImporter>();
    }
}
