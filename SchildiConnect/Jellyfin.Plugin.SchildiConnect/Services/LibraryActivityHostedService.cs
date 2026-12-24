using System.Collections.Concurrent;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>
/// Hosted service that hooks Jellyfin's native library events to auto-fulfill matching media requests
/// and publish bundled release radar alerts as soon as a new title has its metadata –
/// unless the title is locked, in which case nobody hears about it until its QR code is scanned.
/// </summary>
public sealed class LibraryActivityHostedService : IHostedService
{
    private readonly ILibraryManager _libraryManager;
    private readonly IDeskService _deskService;
    private readonly IRadarService _radarService;
    private readonly ReleaseService _releases;
    private readonly ILogger<LibraryActivityHostedService> _logger;

    // ponytail: in memory only – titles whose metadata is still missing when the server restarts are never announced.
    private readonly ConcurrentDictionary<Guid, bool> _unannounced = new();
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

    /// <summary>Gets how long to wait after the metadata: Jellyfin reports the item first and saves its people right after.</summary>
    internal TimeSpan SettleTime { get; init; } = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_subscribed)
        {
            _libraryManager.ItemAdded += OnItemAdded;
            _libraryManager.ItemUpdated += OnItemUpdated;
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
            _libraryManager.ItemUpdated -= OnItemUpdated;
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

        // Only remembered: title, genres, people, and TMDB id are read after this event.
        _unannounced[e.Item.Id] = !_releases.IsKnownTitle(e.Item);
    }

    private void OnItemUpdated(object? sender, ItemChangeEventArgs e)
    {
        // The first refresh saves twice; only the second time, with this date set, the metadata is there.
        // If a provider fails, the date stays empty and the next scan tries again.
        if (e.Item is { } item && item.DateLastRefreshed != default && _unannounced.TryRemove(item.Id, out var isNewRelease))
        {
            _ = AnnounceAsync(item, isNewRelease);
        }
    }

    private void OnItemRemoved(object? sender, ItemChangeEventArgs e)
    {
        if (e.Item is not null)
        {
            _unannounced.TryRemove(e.Item.Id, out _);
            _releases.OnItemRemoved(e.Item);
        }
    }

    private async Task AnnounceAsync(BaseItem item, bool isNewRelease)
    {
        try
        {
            await Task.Delay(SettleTime).ConfigureAwait(false);
            if (ReleaseService.IsHeldBack(item))
            {
                return; // locked in the meantime; unlocking announces it
            }

            // A better file may fulfil a wish, but it is no new release.
            await _deskService.OnItemAddedAsync(item, CancellationToken.None).ConfigureAwait(false);
            if (isNewRelease)
            {
                await _radarService.OnItemAddedAsync(item, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SchildiConnect could not announce new item {ItemId}.", item.Id);
        }
    }
}
