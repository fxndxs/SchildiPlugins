using Jellyfin.Data.Events.Users;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>
/// Puts the lock tag back after a metadata refresh. "Identify" and "Replace all metadata" throw all tags away,
/// which would silently publish a locked title. Jellyfin discovers this class on its own.
/// </summary>
public sealed class ReleaseLockMetadataProvider(ReleaseService releases) :
    ICustomMetadataProvider<Movie>,
    ICustomMetadataProvider<Series>,
    ICustomMetadataProvider<Season>,
    ICustomMetadataProvider<Episode>
{
    /// <inheritdoc />
    public string Name => "SchildiConnect";

    /// <inheritdoc />
    public Task<ItemUpdateType> FetchAsync(Movie item, MetadataRefreshOptions options, CancellationToken cancellationToken) => releases.EnforceAsync(item, cancellationToken);

    /// <inheritdoc />
    public Task<ItemUpdateType> FetchAsync(Series item, MetadataRefreshOptions options, CancellationToken cancellationToken) => releases.EnforceAsync(item, cancellationToken);

    /// <inheritdoc />
    public Task<ItemUpdateType> FetchAsync(Season item, MetadataRefreshOptions options, CancellationToken cancellationToken) => releases.EnforceAsync(item, cancellationToken);

    /// <inheritdoc />
    public Task<ItemUpdateType> FetchAsync(Episode item, MetadataRefreshOptions options, CancellationToken cancellationToken) => releases.EnforceAsync(item, cancellationToken);
}

/// <summary>Blocks the lock tag for new users and follows promotions, demotions, and edited access rules.</summary>
public sealed class ReleaseUserConsumer(ReleaseService releases, IUserManager users) :
    IEventConsumer<UserCreatedEventArgs>,
    IEventConsumer<UserUpdatedEventArgs>
{
    /// <inheritdoc />
    public Task OnEvent(UserCreatedEventArgs eventArgs) => SyncAsync(eventArgs.Argument.Id);

    /// <inheritdoc />
    public Task OnEvent(UserUpdatedEventArgs eventArgs) => SyncAsync(eventArgs.Argument.Id);

    private Task SyncAsync(Guid userId) =>
        users.GetUserById(userId) is { } user ? releases.SyncUserAsync(user) : Task.CompletedTask;
}
