using System.Collections.Concurrent;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiConnect.Services;

/// <summary>
/// Hides titles from everybody except administrators and the users they selected, until the title's QR code is scanned.
/// A locked item carries <see cref="LockTag"/>, and everybody else has that tag among their blocked tags – so Jellyfin
/// itself hides it in every list, search, and client, including everything below a locked series or season.
/// </summary>
public sealed class ReleaseService : IDisposable
{
    /// <summary>Tag on locked items and in the blocked tags of everybody who may not manage releases.</summary>
    public const string LockTag = "schildigesperrt";

    private const int CodeLength = 20;
    private const string NotAllowed = "Only administrators and the users selected in the plugin settings may manage locked titles.";
    private static readonly BaseItemKind[] LockableKinds = [BaseItemKind.Movie, BaseItemKind.Series, BaseItemKind.Season, BaseItemKind.Episode];

    private readonly ILibraryManager _library;
    private readonly IUserManager _users;
    private readonly ReleaseStore _store;
    private readonly IDeskStore _deskStore;
    private readonly IRadarStore _radarStore;
    private readonly IDeskService _desk;
    private readonly IRadarService _radar;
    private readonly IConnectConfigurationProvider _config;
    private readonly TimeProvider _time;

    // Locking and unlocking the same title at once would leave tag and record disagreeing.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // ponytail: in memory only – after a restart between "old file gone" and "new file there" the switch locks the replacement.
    private readonly ConcurrentDictionary<string, byte> _removedVisible = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of <see cref="ReleaseService"/>.</summary>
    public ReleaseService(
        ILibraryManager library,
        IUserManager users,
        ReleaseStore store,
        IDeskStore deskStore,
        IRadarStore radarStore,
        IDeskService desk,
        IRadarService radar,
        IConnectConfigurationProvider config)
        : this(library, users, store, deskStore, radarStore, desk, radar, config, TimeProvider.System)
    {
    }

    internal ReleaseService(
        ILibraryManager library,
        IUserManager users,
        ReleaseStore store,
        IDeskStore deskStore,
        IRadarStore radarStore,
        IDeskService desk,
        IRadarService radar,
        IConnectConfigurationProvider config,
        TimeProvider time)
    {
        _library = library;
        _users = users;
        _store = store;
        _deskStore = deskStore;
        _radarStore = radarStore;
        _desk = desk;
        _radar = radar;
        _config = config;
        _time = time;
    }

    /// <summary>
    /// Locks titles and returns their code. A single title keeps the code it already has, even one it shares;
    /// several titles get a common one.
    /// </summary>
    public async Task<ConnectOperationResult<ReleaseDto>> LockAsync(User user, IReadOnlyCollection<Guid> itemIds, CancellationToken ct)
    {
        if (!ConnectHelper.MayManageReleases(user, _config.Current))
        {
            return ConnectOperationResult<ReleaseDto>.Forbidden(NotAllowed);
        }

        var ids = itemIds.ToHashSet();
        var items = ids.Select(id => ConnectHelper.GetAccessibleItem(_library, id, user)).OfType<BaseItem>().ToList();
        if (items.Count == 0 || items.Count != ids.Count)
        {
            return ConnectOperationResult<ReleaseDto>.NotFound("Item not found.");
        }

        if (!items.All(IsLockable))
        {
            return ConnectOperationResult<ReleaseDto>.BadRequest("Only movies, series, seasons, and episodes can be locked.");
        }

        var code = string.Empty;
        foreach (var item in items)
        {
            code = (await HoldAsync(item, ItemUpdateType.MetadataEdit, ct).ConfigureAwait(false)).Code;

            // Somebody may already have been told about it: take back what names the title.
            var affected = EpisodesBelow(item).Select(e => e.Id).Append(item.Id).ToHashSet();
            await _radarStore.RemoveItemsAsync(affected, ct).ConfigureAwait(false);
            await _deskStore.ReopenFulfilledAsync(item.Id, _time.GetUtcNow(), ct).ConfigureAwait(false);
        }

        if (items.Count > 1)
        {
            code = await _store.ShareCodeAsync(ids, ConnectHelper.GenerateShortCode(CodeLength), ct).ConfigureAwait(false);
        }

        var records = await _store.GetByCodeAsync(code, ct).ConfigureAwait(false);
        return ConnectOperationResult<ReleaseDto>.Ok(Map(records
            .Where(r => r.UnlockedAtUtc is null)
            .Select(r => (r, ConnectHelper.GetAccessibleItem(_library, r.ItemId, user)!))
            .Where(r => r.Item2 is not null)));
    }

    /// <summary>Lists every code with its locked titles, newest first. Release managers only get those from libraries they can open.</summary>
    public async Task<ConnectOperationResult<IReadOnlyList<ReleaseDto>>> GetLockedAsync(User user, CancellationToken ct)
    {
        if (!ConnectHelper.MayManageReleases(user, _config.Current))
        {
            return ConnectOperationResult<IReadOnlyList<ReleaseDto>>.Forbidden(NotAllowed);
        }

        // The tag is the truth: a title whose record got lost shows up here too and gets a new code.
        var items = _library.GetItemList(new InternalItemsQuery { Tags = [LockTag], IncludeItemTypes = LockableKinds, Recursive = true });
        var locked = new List<(ReleaseRecord Record, BaseItem Item)>();
        foreach (var item in items)
        {
            if (!ConnectHelper.IsAdmin(user) && ConnectHelper.GetAccessibleItem(_library, item.Id, user) is null)
            {
                continue;
            }

            var record = await _store.FindAsync(r => r.ItemId == item.Id && r.UnlockedAtUtc is null, ct).ConfigureAwait(false)
                ?? await HoldAsync(item, ItemUpdateType.MetadataEdit, ct).ConfigureAwait(false);
            locked.Add((record, item));
        }

        return ConnectOperationResult<IReadOnlyList<ReleaseDto>>.Ok(
            locked.GroupBy(l => l.Record.Code).Select(Map).OrderByDescending(r => r.LockedAtUtc).ToList());
    }

    /// <summary>Turns "lock new titles" on or off for the whole server.</summary>
    public ConnectOperationResult<bool> SetLockNewItems(User user, bool enabled)
    {
        if (!ConnectHelper.MayManageReleases(user, _config.Current))
        {
            return ConnectOperationResult<bool>.Forbidden(NotAllowed);
        }

        _config.Current.LockNewItems = enabled;
        _config.Save();
        return ConnectOperationResult<bool>.Ok(true);
    }

    /// <summary>Returns how many titles a code would unlock, or null when it does not exist. Never changes anything.</summary>
    public async Task<int?> CountLockedAsync(string code, CancellationToken ct)
    {
        var records = await _store.GetByCodeAsync(code, ct).ConfigureAwait(false);
        return records.Count == 0 ? null : records.Count(r => r.UnlockedAtUtc is null);
    }

    /// <summary>Unlocks the titles behind a code for everybody. The code is the permission; the user only decides which titles the answer names.</summary>
    public async Task<ConnectOperationResult<ReleaseUnlockDto>> UnlockAsync(string code, User? user, CancellationToken ct)
    {
        var now = _time.GetUtcNow();
        IReadOnlyList<ReleaseRecord> records;
        List<BaseItem> items;
        List<BaseItem> released;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Record first: were the server to stop in between, the next scan finishes the job.
            records = await _store.UnlockAsync(code, now, ct).ConfigureAwait(false);
            if (records.Count == 0)
            {
                return ConnectOperationResult<ReleaseUnlockDto>.NotFound("Code not found.");
            }

            items = records.Select(r => _library.GetItemById(r.ItemId)).OfType<BaseItem>()
                .OrderBy(i => i.ParentIndexNumber).ThenBy(i => i.IndexNumber).ToList();

            // All tags first: a season and one of its episodes may share the code.
            var unlocked = items.Where(i => SetTag(i, locked: false)).ToList();
            released = unlocked.Concat(unlocked.SelectMany(EpisodesBelow).Where(e => !IsHeldBack(e))).DistinctBy(i => i.Id).ToList();
            foreach (var entry in released)
            {
                // "Recently added" sorts by this date; without it the title would appear far down, as of its upload.
                entry.DateCreated = now.UtcDateTime;
                await entry.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }

        // An episode of a locked series stays hidden; whoever unlocks the series announces it.
        foreach (var entry in released.Where(e => !IsHeldBack(e)))
        {
            await _desk.OnItemAddedAsync(entry, CancellationToken.None).ConfigureAwait(false);
            await _radar.OnItemAddedAsync(entry, CancellationToken.None).ConfigureAwait(false);
        }

        return ConnectOperationResult<ReleaseUnlockDto>.Ok(new ReleaseUnlockDto
        {
            ItemId = items.FirstOrDefault(i => !IsHeldBack(i))?.Id ?? records[0].ItemId,
            PublicUrl = PublicUrl($"/SchildiConnect/u/{code}"),
            TitleCount = records.Count,
            Items = user is null
                ? []
                : items.Where(i => ConnectHelper.GetAccessibleItem(_library, i.Id, user) is not null).Select(i => ConnectHelper.ToItemSummary(i, i.Id)).ToList(),
            AlreadyUnlocked = released.Count == 0,
            StillHidden = items.Count > 0 && items.All(IsHeldBack)
        });
    }

    /// <summary>
    /// Decides what happens to an item the scan has just added. Returns true when it is hidden and must not be announced:
    /// because its title was locked before the file got replaced, because it belongs to a locked series or season,
    /// or because the administrator wants every new title locked.
    /// </summary>
    public async Task<bool> HoldBackNewItemAsync(BaseItem item, CancellationToken ct)
    {
        if (!IsLockable(item))
        {
            return false;
        }

        if (item is Episode { IndexNumber: null } unnumbered)
        {
            // Jellyfin does the same a moment later; the key needs the number now.
            _library.FillMissingEpisodeNumbersFromPath(unnumbered, false);
        }

        var key = KeyOf(item);
        var known = await _store.FindAsync(r => r.Key == key, ct).ConfigureAwait(false);
        if (known is { UnlockedAtUtc: null })
        {
            await HoldAsync(item, ItemUpdateType.None, ct).ConfigureAwait(false);
            return true;
        }

        if (IsHeldBack(item) || (item is Episode episode && await IsSeasonLockedAsync(episode, ct).ConfigureAwait(false)))
        {
            return true;
        }

        // A season without a folder only appears after its episodes, and those already have their own codes.
        // ponytail: so everybody sees an empty "Season 2" until its first episode is unlocked.
        if (!_config.Current.LockNewItems || known is not null || string.IsNullOrEmpty(item.Path) || IsKnownTitle(item))
        {
            return false;
        }

        // ponytail: Jellyfin saves first and tells afterwards, so a new title is visible for some 15 ms.
        // ItemUpdateType.None: a higher one would write an NFO before Jellyfin has read the one lying there.
        await HoldAsync(item, ItemUpdateType.None, ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Remembers a removed visible title, so its replacement file does not count as a new title.</summary>
    public void OnItemRemoved(BaseItem item)
    {
        if (IsLockable(item) && !IsHeldBack(item))
        {
            _removedVisible.TryAdd(KeyOf(item), 0);
        }
    }

    /// <summary>Restores the tag (or its absence) after a metadata refresh; items without a record are left alone.</summary>
    public async Task<ItemUpdateType> EnforceAsync(BaseItem item, CancellationToken ct)
    {
        var record = await _store.FindAsync(r => r.ItemId == item.Id, ct).ConfigureAwait(false);
        return record is not null && SetTag(item, locked: record.UnlockedAtUtc is null)
            ? ItemUpdateType.MetadataImport
            : ItemUpdateType.None;
    }

    /// <summary>Makes sure everybody who may not manage releases has the lock tag among their blocked tags.</summary>
    public async Task SyncUsersAsync()
    {
        foreach (var user in _users.GetUsers())
        {
            await SyncUserAsync(user).ConfigureAwait(false);
        }
    }

    /// <summary>Adds the lock tag to a user's blocked tags, or takes it away from somebody who may manage releases.</summary>
    public async Task SyncUserAsync(User user)
    {
        var blocked = user.GetPreference(PreferenceKind.BlockedTags);
        var isBlocked = blocked.Contains(LockTag, StringComparer.OrdinalIgnoreCase);
        if (isBlocked != ConnectHelper.MayManageReleases(user, _config.Current))
        {
            return;
        }

        user.SetPreference(
            PreferenceKind.BlockedTags,
            isBlocked ? blocked.Where(t => !IsLockTag(t)).ToArray() : [.. blocked, LockTag]);
        await _users.UpdateUserAsync(user).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    private static bool IsLockTag(string tag) => string.Equals(tag, LockTag, StringComparison.OrdinalIgnoreCase);

    private static bool HasLockTag(BaseItem? item) => item?.Tags?.Any(IsLockTag) == true;

    internal static bool IsLockable(BaseItem item) => !item.IsVirtualItem && LockableKinds.Contains(item.GetBaseItemKind());

    /// <summary>Whether the item or anything it belongs to is locked.</summary>
    internal static bool IsHeldBack(BaseItem item) => item switch
    {
        Episode e => HasLockTag(e) || HasLockTag(e.Season) || HasLockTag(e.Series),
        Season s => HasLockTag(s) || HasLockTag(s.Series),
        _ => HasLockTag(item)
    };

    /// <summary>
    /// What stays the same when the file behind a title is replaced by a better one. Goes through <c>Series</c>:
    /// when the scan announces an episode, its <c>SeriesId</c> is still empty.
    /// </summary>
    private static string KeyOf(BaseItem item) => item switch
    {
        Episode { IndexNumber: not null, Series: { } series } e => $"episode:{series.Id:N}:{e.ParentIndexNumber}:{e.IndexNumber}",
        Season { Series: { } series } s => SeasonKey(series.Id, s.IndexNumber),
        // ponytail: movies lying side by side in one folder are only recognised under the same file name.
        Movie { IsInMixedFolder: false } m => $"movie:{m.ContainingFolderPath}",
        _ => $"path:{item.Path}"
    };

    private static string SeasonKey(Guid seriesId, int? number) => $"season:{seriesId:N}:{number}";

    private static bool SetTag(BaseItem item, bool locked)
    {
        if (HasLockTag(item) == locked)
        {
            return false;
        }

        item.Tags = locked ? [.. item.Tags ?? [], LockTag] : item.Tags.Where(t => !IsLockTag(t)).ToArray();
        return true;
    }

    /// <summary>An episode of a season without a folder does not know its season yet when the scan adds it.</summary>
    private async Task<bool> IsSeasonLockedAsync(Episode episode, CancellationToken ct)
    {
        var key = SeasonKey(episode.Series?.Id ?? Guid.Empty, episode.ParentIndexNumber);
        return await _store.FindAsync(r => r.UnlockedAtUtc is null && r.Key == key, ct).ConfigureAwait(false) is not null;
    }

    /// <summary>Whether the title was visible before: its file got replaced, or a further version joined it.</summary>
    public bool IsKnownTitle(BaseItem item) =>
        _removedVisible.ContainsKey(KeyOf(item))
        || (item is Video video && (video.LocalAlternateVersions ?? []).Any(path =>
            _library.FindByPath(path, false) is { } version && version.DateLastRefreshed != default));

    private IReadOnlyList<Episode> EpisodesBelow(BaseItem item) => item is Series or Season
        ? _library.GetItemList(new InternalItemsQuery { AncestorIds = [item.Id], IncludeItemTypes = [BaseItemKind.Episode], IsVirtualItem = false, Recursive = true })
            .OfType<Episode>().ToList()
        : [];

    private async Task<ReleaseRecord> HoldAsync(BaseItem item, ItemUpdateType reason, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await SyncUsersAsync().ConfigureAwait(false);
            var record = await _store.LockAsync(item.Id, KeyOf(item), ConnectHelper.GenerateShortCode(CodeLength), _time.GetUtcNow(), ct).ConfigureAwait(false);
            if (SetTag(item, locked: true))
            {
                await item.UpdateToRepositoryAsync(reason, ct).ConfigureAwait(false);
            }

            return record;
        }
        finally
        {
            _gate.Release();
        }
    }

    private string? PublicUrl(string path) =>
        _config.Current.GetNormalizedPublicBaseUrl() is { } publicBase ? publicBase + path : null;

    /// <summary>Turns the locked titles of one code into what the app shows.</summary>
    private ReleaseDto Map(IEnumerable<(ReleaseRecord Record, BaseItem Item)> locked)
    {
        var entries = locked.OrderBy(l => l.Item.ParentIndexNumber).ThenBy(l => l.Item.IndexNumber).ToList();
        var items = entries.Select(l => ConnectHelper.ToItemSummary(l.Item, l.Item.Id)).ToList();
        var code = entries[0].Record.Code;
        var path = $"/SchildiConnect/u/{code}";
        return new ReleaseDto
        {
            Code = code,
            UnlockPath = path,
            PublicUrl = PublicUrl(path),
            ItemId = items[0].ItemId,
            Item = items[0],
            Items = items,
            LockedAtUtc = entries.Max(l => l.Record.LockedAtUtc)
        };
    }
}
