using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>
/// Hosted service that hooks Jellyfin's native <see cref="ILibraryManager.ItemAdded"/> event
/// to auto-fulfill matching media requests and publish bundled release radar alerts.
/// </summary>
public sealed class LibraryActivityHostedService : IHostedService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IDeskService _deskService;
    private readonly IRadarService _radarService;
    private readonly ILogger<LibraryActivityHostedService> _logger;
    private bool _subscribed;

    /// <summary>Initializes a new instance of <see cref="LibraryActivityHostedService"/>.</summary>
    public LibraryActivityHostedService(
        ILibraryManager libraryManager,
        IDeskService deskService,
        IRadarService radarService,
        ILogger<LibraryActivityHostedService> logger)
    {
        _libraryManager = libraryManager;
        _deskService = deskService;
        _radarService = radarService;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_subscribed)
        {
            _libraryManager.ItemAdded += OnItemAdded;
            _subscribed = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_subscribed)
        {
            _libraryManager.ItemAdded -= OnItemAdded;
            _subscribed = false;
        }

        return Task.CompletedTask;
    }

    private void OnItemAdded(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is null)
        {
            return;
        }

        _ = ProcessAddedItemAsync(e);
    }

    private async Task ProcessAddedItemAsync(ItemChangeEventArgs e)
    {
        try
        {
            await _deskService.OnItemAddedAsync(e.Item, CancellationToken.None).ConfigureAwait(false);
            await _radarService.OnItemAddedAsync(e.Item, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error processing ItemAdded event in SchildiConnect for item {ItemId}.", e.Item.Id);
        }
    }
}
