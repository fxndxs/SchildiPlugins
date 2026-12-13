using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SchildiLibrary.Services;

/// <summary>
/// Hosted service that listens to Jellyfin's native <see cref="IUserDataManager.UserDataSaved"/> event
/// to automatically remove finished items from the user's dedicated watchlist when configured.
/// </summary>
public sealed class WatchlistAutoCleanHostedService : IHostedService
{
    private readonly IUserDataManager _userDataManager;
    private readonly IWatchlistService _watchlist;
    private readonly ILogger<WatchlistAutoCleanHostedService> _logger;
    private bool _subscribed;

    /// <summary>Initializes a new instance of <see cref="WatchlistAutoCleanHostedService"/>.</summary>
    public WatchlistAutoCleanHostedService(
        IUserDataManager userDataManager,
        IWatchlistService watchlist,
        ILogger<WatchlistAutoCleanHostedService> logger)
    {
        _userDataManager = userDataManager;
        _watchlist = watchlist;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_subscribed)
        {
            _userDataManager.UserDataSaved += OnUserDataSaved;
            _subscribed = true;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_subscribed)
        {
            _userDataManager.UserDataSaved -= OnUserDataSaved;
            _subscribed = false;
        }

        return Task.CompletedTask;
    }

    private void OnUserDataSaved(object? sender, UserDataSaveEventArgs e)
    {
        if (e.UserId == Guid.Empty || e.Item is null || e.UserData is null || !e.UserData.Played)
        {
            return;
        }

        _ = HandlePlayedAsync(e.UserId, e.Item.Id);
    }

    private async Task HandlePlayedAsync(Guid userId, Guid itemId)
    {
        try
        {
            await _watchlist.OnUserDataSavedAsync(userId, itemId, isPlayed: true, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Watchlist auto-clean failed for item {ItemId}.", itemId);
        }
    }
}
