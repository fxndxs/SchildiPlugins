using Jellyfin.Data.Events.Users;
using Jellyfin.Plugin.SchildiConnect.Services;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SchildiConnect;

/// <summary>Registers all modular SchildiConnect stores, services, and hosted event listeners with Jellyfin DI.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IPluginDataPathProvider, PluginDataPathProvider>();
        serviceCollection.AddSingleton<IConnectConfigurationProvider, PluginConnectConfigurationProvider>();

        serviceCollection.AddSingleton<IMessageStore, JsonMessageStore>();
        serviceCollection.AddSingleton<IVoteStore, JsonVoteStore>();
        serviceCollection.AddSingleton<IDeskStore, JsonDeskStore>();
        serviceCollection.AddSingleton<IRadarStore, JsonRadarStore>();
        serviceCollection.AddSingleton<ReleaseStore>();

        serviceCollection.AddSingleton<ILiveNotificationDispatcher, SessionNotificationDispatcher>();
        serviceCollection.AddSingleton<IMessageService, MessageService>();
        serviceCollection.AddSingleton<IVoteService, VoteService>();
        serviceCollection.AddSingleton<IDeskService, DeskService>();
        serviceCollection.AddSingleton<IRadarService, RadarService>();
        serviceCollection.AddSingleton<ReleaseService>();

        serviceCollection.AddScoped<IEventConsumer<UserCreatedEventArgs>, ReleaseUserConsumer>();
        serviceCollection.AddScoped<IEventConsumer<UserUpdatedEventArgs>, ReleaseUserConsumer>();

        serviceCollection.AddHostedService<LibraryActivityHostedService>();
    }
}
