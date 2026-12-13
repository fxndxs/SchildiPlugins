using Jellyfin.Plugin.SchildiMessage.Services;
using Jellyfin.Plugin.SchildiMessage.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SchildiMessage;

/// <summary>
/// Registers SchildiMessage stores, notification dispatcher, and services with Jellyfin's DI container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IMessageConfigurationProvider, PluginMessageConfigurationProvider>();
        serviceCollection.AddSingleton<IPluginDataPathProvider, PluginDataPathProvider>();
        serviceCollection.AddSingleton<IMessageStore, JsonMessageStore>();
        serviceCollection.AddSingleton<IShareLinkStore, JsonShareLinkStore>();
        serviceCollection.AddSingleton<IMessagePreferencesStore, JsonMessagePreferencesStore>();
        serviceCollection.AddSingleton<ILiveNotificationDispatcher, SessionNotificationDispatcher>();
        serviceCollection.AddScoped<IMessageService, MessageService>();
    }
}
