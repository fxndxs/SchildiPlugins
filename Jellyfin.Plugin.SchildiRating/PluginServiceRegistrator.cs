using Jellyfin.Plugin.SchildiRating.Services;
using Jellyfin.Plugin.SchildiRating.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SchildiRating;

/// <summary>
/// Registers plugin services with Jellyfin's dependency injection container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<ISocialConfigurationProvider, PluginSocialConfigurationProvider>();
        serviceCollection.AddSingleton<IPluginDataPathProvider, PluginDataPathProvider>();
        serviceCollection.AddSingleton<ICommentStore, JsonCommentStore>();
        serviceCollection.AddSingleton<IUserPreferencesStore, JsonUserPreferencesStore>();
        serviceCollection.AddScoped<ISocialService, SocialService>();
    }
}
