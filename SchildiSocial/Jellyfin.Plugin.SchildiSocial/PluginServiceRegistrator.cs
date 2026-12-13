using Jellyfin.Plugin.SchildiSocial.Services;
using Jellyfin.Plugin.SchildiSocial.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.SchildiSocial;

/// <summary>Registers all modular SchildiSocial stores and services with Jellyfin DI.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IPluginDataPathProvider, PluginDataPathProvider>();
        serviceCollection.AddSingleton<ISocialConfigurationProvider, PluginSocialConfigurationProvider>();

        serviceCollection.AddSingleton<ICommentStore, JsonCommentStore>();
        serviceCollection.AddSingleton<IMomentStore, JsonMomentStore>();
        serviceCollection.AddSingleton<ISocialPreferencesStore, JsonSocialPreferencesStore>();

        serviceCollection.AddSingleton<IReactionService, ReactionService>();
        serviceCollection.AddSingleton<ICommentService, CommentService>();
        serviceCollection.AddSingleton<IMomentService, MomentService>();
        serviceCollection.AddSingleton<ISocialPreferencesService, SocialPreferencesService>();
    }
}
