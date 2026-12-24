using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>
/// Hosted service that hooks Jellyfin's native <see cref="ILibraryManager.ItemAdded"/> event
/// to auto-fulfill matching media requests and publish bundled release radar alerts –
/// unless the title is locked, in which case nobody hears about it until its QR code is scanned.
/// </summary>
public sealed class LibraryActivityHostedService : IHostedService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IDeskService _deskService;
    private readonly IRadarService _radarService;
    private readonly ReleaseService _releases;
    private readonly ILogger<LibraryActivityHostedService> _logger;
    private bool _subscribed;

    /// <summary>Initializes a new instance of <see cref="LibraryActivityHostedService"/>.</summary>
    public LibraryActivityHostedService(
        ILibraryManager libraryManager,
        IDeskService deskService,
        IRadarService radarService,
        ReleaseService releases,
        ILogger<LibraryActivityHostedService> logger)
    {
        _libraryManager = libraryManager;
        _deskService = deskService;
        _radarService = radarService;
        _releases = releases;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_subscribed)
        {
            _libraryManager.ItemAdded += OnItemAdded;
            _libraryManager.ItemRemoved += OnItemRemoved;
            if (Plugin.Instance is { } plugin)
            {
                plugin.ConfigurationChanged += OnConfigurationChanged;
            }

            _subscribed = true;
        }

        await SyncUsersAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_subscribed)
        {
            _libraryManager.ItemAdded -= OnItemAdded;
            _libraryManager.ItemRemoved -= OnItemRemoved;
            if (Plugin.Instance is { } plugin)
            {
                plugin.ConfigurationChanged -= OnConfigurationChanged;
            }

            _subscribed = false;
        }

        return Task.CompletedTask;
    }

    // Blocking on purpose: "Save" only succeeds once a deselected user no longer sees locked titles.
    private void OnConfigurationChanged(object? sender, BasePluginConfiguration e) => SyncUsersAsync().GetAwaiter().GetResult();

    private async Task SyncUsersAsync()
    {
        try
        {
            await _releases.SyncUsersAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SchildiConnect could not hide locked titles from all users.");
        }
    }

    private void OnItemAdded(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is null)
        {
            return;
        }

        try
        {
            // Blocking on purpose: the scan waits for this handler, so a title is hidden before anybody can come across it.
            if (_releases.HoldBackNewItemAsync(e.Item, CancellationToken.None).GetAwaiter().GetResult())
            {
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SchildiConnect could not decide whether to lock new item {ItemId}; it is not announced.", e.Item.Id);
            return;
        }

        _ = ProcessAddedItemAsync(e);
    }

    private void OnItemRemoved(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is not null)
        {
            _releases.OnItemRemoved(e.Item);
        }
    }

    private async Task ProcessAddedItemAsync(ItemChangeEventArgs e)
    {
        try
        {
            // A better file may fulfil a wish, but it is no new release.
            var isNewRelease = !_releases.IsKnownTitle(e.Item);
            await _deskService.OnItemAddedAsync(e.Item, CancellationToken.None).ConfigureAwait(false);
            if (isNewRelease)
            {
                await _radarService.OnItemAddedAsync(e.Item, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Error processing ItemAdded event in SchildiConnect for item {ItemId}.", e.Item.Id);
        }
    }
}
