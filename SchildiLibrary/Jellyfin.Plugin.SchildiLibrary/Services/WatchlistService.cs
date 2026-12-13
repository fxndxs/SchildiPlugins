using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiLibrary.Services;

/// <summary>Manages dedicated per-user watchlists separated from Jellyfin favorites.</summary>
public interface IWatchlistService
{
    /// <summary>Returns capabilities and limits.</summary>
    LibraryPluginInfoDto GetPluginInfo();

    /// <summary>Lists caller's accessible watchlist items.</summary>
    Task<LibraryOperationResult<WatchlistResponseDto>> GetWatchlistAsync(User user, CancellationToken ct);

    /// <summary>Adds an accessible item to the caller's watchlist.</summary>
    Task<LibraryOperationResult<WatchlistItemDto>> AddAsync(User user, Guid itemId, CancellationToken ct);

    /// <summary>Removes an item from the caller's watchlist.</summary>
    Task<LibraryOperationResult<bool>> RemoveAsync(User user, Guid itemId, CancellationToken ct);

    /// <summary>Auto-removes played items when configured.</summary>
    Task OnUserDataSavedAsync(Guid userId, Guid itemId, bool isPlayed, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IWatchlistService"/>.</summary>
public sealed class WatchlistService : IWatchlistService
{
    private readonly ILibraryManager _library;
    private readonly IUserDataManager _userData;
    private readonly IWatchlistStore _store;
    private readonly ILibraryConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="WatchlistService"/>.</summary>
    public WatchlistService(
        ILibraryManager library,
        IUserDataManager userData,
        IWatchlistStore store,
        ILibraryConfigurationProvider config)
        : this(library, userData, store, config, TimeProvider.System)
    {
    }

    internal WatchlistService(
        ILibraryManager library,
        IUserDataManager userData,
        IWatchlistStore store,
        ILibraryConfigurationProvider config,
        TimeProvider time)
    {
        _library = library;
        _userData = userData;
        _store = store;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public LibraryPluginInfoDto GetPluginInfo()
    {
        var cfg = _config.Current;
        return new LibraryPluginInfoDto
        {
            PluginName = "SchildiLibrary",
            Version = _config.PluginVersion,
            WatchlistEnabled = cfg.EnableWatchlist,
            AutoRemovePlayedFromWatchlist = cfg.AutoRemovePlayedFromWatchlist,
            ListsEnabled = cfg.EnableLists,
            SmartListsEnabled = cfg.EnableSmartLists,
            BookSyncEnabled = cfg.EnableBookSync,
            ProfileSyncEnabled = cfg.EnableProfileSync,
            MaxListsPerUser = cfg.GetEffectiveMaxLists(),
            MaxEntriesPerList = cfg.GetEffectiveMaxEntries()
        };
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<WatchlistResponseDto>> GetWatchlistAsync(User user, CancellationToken ct)
    {
        if (!_config.Current.EnableWatchlist) return LibraryOperationResult<WatchlistResponseDto>.Forbidden("Watchlist is disabled.");
        var records = await _store.GetByUserAsync(user.Id, ct).ConfigureAwait(false);
        var items = new List<WatchlistItemDto>();

        foreach (var rec in records)
        {
            var item = _library.GetItemById<BaseItem>(rec.ItemId, user);
            if (item is null) continue;
            var ud = _userData.GetUserData(user, item);
            items.Add(Map(item, rec.AddedAtUtc, ud?.Played == true));
        }

        return LibraryOperationResult<WatchlistResponseDto>.Ok(new WatchlistResponseDto
        {
            Items = items,
            TotalRecordCount = items.Count
        });
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<WatchlistItemDto>> AddAsync(User user, Guid itemId, CancellationToken ct)
    {
        if (!_config.Current.EnableWatchlist) return LibraryOperationResult<WatchlistItemDto>.Forbidden("Watchlist is disabled.");
        var item = _library.GetItemById<BaseItem>(itemId, user);
        if (item is null) return LibraryOperationResult<WatchlistItemDto>.NotFound("Item not found.");

        var rec = await _store.AddAsync(user.Id, item.Id, _time.GetUtcNow(), ct).ConfigureAwait(false);
        var ud = _userData.GetUserData(user, item);
        return LibraryOperationResult<WatchlistItemDto>.Ok(Map(item, rec.AddedAtUtc, ud?.Played == true));
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<bool>> RemoveAsync(User user, Guid itemId, CancellationToken ct)
    {
        if (!_config.Current.EnableWatchlist) return LibraryOperationResult<bool>.Forbidden("Watchlist is disabled.");
        await _store.RemoveAsync(user.Id, itemId, ct).ConfigureAwait(false);
        return LibraryOperationResult<bool>.Ok(true);
    }

    /// <inheritdoc />
    public async Task OnUserDataSavedAsync(Guid userId, Guid itemId, bool isPlayed, CancellationToken ct)
    {
        if (isPlayed && _config.Current.EnableWatchlist && _config.Current.AutoRemovePlayedFromWatchlist)
        {
            await _store.RemoveAsync(userId, itemId, ct).ConfigureAwait(false);
        }
    }

    private static WatchlistItemDto Map(BaseItem item, DateTimeOffset addedAt, bool isPlayed) => new()
    {
        ItemId = item.Id,
        Name = item.Name ?? string.Empty,
        ItemType = item.GetBaseItemKind().ToString(),
        ProductionYear = item.ProductionYear,
        RunTimeTicks = item.RunTimeTicks,
        AddedAtUtc = addedAt,
        IsPlayed = isPlayed
    };
}
