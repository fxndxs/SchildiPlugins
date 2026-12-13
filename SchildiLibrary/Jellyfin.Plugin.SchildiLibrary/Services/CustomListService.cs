using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiLibrary.Services;

/// <summary>Manages Timelines, Custom/Collaborative lists, Smart lists, and server-side TMDB/ItemId resolution.</summary>
public interface ICustomListService
{
    /// <summary>Gets all lists visible to the calling user (own + shared/collaborative).</summary>
    Task<LibraryOperationResult<IReadOnlyList<CustomListDto>>> GetListsAsync(User user, string? kindFilter, CancellationToken ct);

    /// <summary>Creates a new Timeline, Custom, or Smart list.</summary>
    Task<LibraryOperationResult<CustomListDto>> CreateListAsync(User user, SaveListRequest request, CancellationToken ct);

    /// <summary>Updates list metadata, entries, or smart filter.</summary>
    Task<LibraryOperationResult<CustomListDto>> UpdateListAsync(User user, Guid listId, SaveListRequest request, CancellationToken ct);

    /// <summary>Deletes a list owned by the caller (or any list as admin).</summary>
    Task<LibraryOperationResult<bool>> DeleteListAsync(User user, Guid listId, CancellationToken ct);

    /// <summary>Adds an entry to a Timeline or Custom/Collaborative list.</summary>
    Task<LibraryOperationResult<CustomListDto>> AddEntryAsync(User user, Guid listId, AddListEntryRequest request, CancellationToken ct);

    /// <summary>Removes an entry from a Timeline or Custom/Collaborative list.</summary>
    Task<LibraryOperationResult<CustomListDto>> RemoveEntryAsync(User user, Guid listId, Guid entryId, CancellationToken ct);

    /// <summary>Reorders entries inside a list.</summary>
    Task<LibraryOperationResult<CustomListDto>> ReorderEntriesAsync(User user, Guid listId, ReorderListEntriesRequest request, CancellationToken ct);

    /// <summary>Resolves all entries (or executes smart rules) with live availability and watched progress.</summary>
    Task<LibraryOperationResult<ResolvedListDto>> ResolveListAsync(User user, Guid listId, CancellationToken ct);
}

/// <summary>Implementation of <see cref="ICustomListService"/>.</summary>
public sealed class CustomListService : ICustomListService
{
    private readonly IUserManager _users;
    private readonly ILibraryManager _library;
    private readonly IUserDataManager _userData;
    private readonly ICustomListStore _store;
    private readonly ISmartListEvaluator _smartEvaluator;
    private readonly ILibraryConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="CustomListService"/>.</summary>
    public CustomListService(
        IUserManager users,
        ILibraryManager library,
        IUserDataManager userData,
        ICustomListStore store,
        ISmartListEvaluator smartEvaluator,
        ILibraryConfigurationProvider config)
        : this(users, library, userData, store, smartEvaluator, config, TimeProvider.System)
    {
    }

    internal CustomListService(
        IUserManager users,
        ILibraryManager library,
        IUserDataManager userData,
        ICustomListStore store,
        ISmartListEvaluator smartEvaluator,
        ILibraryConfigurationProvider config,
        TimeProvider time)
    {
        _users = users;
        _library = library;
        _userData = userData;
        _store = store;
        _smartEvaluator = smartEvaluator;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<IReadOnlyList<CustomListDto>>> GetListsAsync(User user, string? kindFilter, CancellationToken ct)
    {
        if (!_config.Current.EnableLists) return LibraryOperationResult<IReadOnlyList<CustomListDto>>.Forbidden("Lists are disabled.");
        var visible = await _store.GetVisibleAsync(user.Id, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(kindFilter))
        {
            visible = visible.Where(l => string.Equals(l.Kind, kindFilter.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return LibraryOperationResult<IReadOnlyList<CustomListDto>>.Ok(visible.Select(l => Map(l, user)).ToList());
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<CustomListDto>> CreateListAsync(User user, SaveListRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableLists) return LibraryOperationResult<CustomListDto>.Forbidden("Lists are disabled.");

        var kind = NormalizeKind(request.Kind);
        if (kind == "Smart" && !cfg.EnableSmartLists)
            return LibraryOperationResult<CustomListDto>.Forbidden("Smart lists are disabled.");

        var name = NormalizeText(request.Name, 120);
        if (string.IsNullOrEmpty(name)) return LibraryOperationResult<CustomListDto>.BadRequest("List name is required.");

        if (await _store.CountOwnedAsync(user.Id, ct).ConfigureAwait(false) >= cfg.GetEffectiveMaxLists())
            return LibraryOperationResult<CustomListDto>.BadRequest("Maximum list limit reached for this account.");

        var entries = NormalizeEntries(request.Entries, cfg.GetEffectiveMaxEntries());
        var record = new CustomListRecord
        {
            Id = Guid.NewGuid(),
            OwnerUserId = user.Id,
            Name = name,
            Description = NormalizeText(request.Description, 400),
            Kind = kind,
            Visibility = NormalizeVisibility(request.Visibility),
            Entries = kind == "Smart" ? [] : entries,
            SmartFilter = kind == "Smart" ? (request.SmartFilter ?? new SmartListFilterDto()) : null,
            UpdatedAtUtc = _time.GetUtcNow()
        };

        await _store.AddAsync(record, ct).ConfigureAwait(false);
        return LibraryOperationResult<CustomListDto>.Ok(Map(record, user));
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<CustomListDto>> UpdateListAsync(User user, Guid listId, SaveListRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableLists) return LibraryOperationResult<CustomListDto>.Forbidden("Lists are disabled.");

        var forbidden = false;
        var updated = await _store.MutateAsync(listId, list =>
        {
            if (!CanManage(list, user))
            {
                forbidden = true;
                return false;
            }

            var name = NormalizeText(request.Name, 120);
            if (!string.IsNullOrEmpty(name)) list.Name = name;
            list.Description = NormalizeText(request.Description, 400);
            list.Visibility = NormalizeVisibility(request.Visibility);
            if (list.Kind == "Smart" && request.SmartFilter is not null)
            {
                list.SmartFilter = request.SmartFilter;
            }
            else if (request.Entries is not null)
            {
                list.Entries = NormalizeEntries(request.Entries, cfg.GetEffectiveMaxEntries());
            }

            list.UpdatedAtUtc = _time.GetUtcNow();
            return true;
        }, ct).ConfigureAwait(false);

        if (updated is null) return LibraryOperationResult<CustomListDto>.NotFound("List not found.");
        if (forbidden) return LibraryOperationResult<CustomListDto>.Forbidden("Only the owner or an administrator may update list settings.");
        return LibraryOperationResult<CustomListDto>.Ok(Map(updated, user));
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<bool>> DeleteListAsync(User user, Guid listId, CancellationToken ct)
    {
        var existing = await _store.GetByIdAsync(listId, ct).ConfigureAwait(false);
        if (existing is null) return LibraryOperationResult<bool>.NotFound("List not found.");
        if (!CanManage(existing, user)) return LibraryOperationResult<bool>.Forbidden("Not authorized to delete this list.");
        await _store.DeleteAsync(listId, ct).ConfigureAwait(false);
        return LibraryOperationResult<bool>.Ok(true);
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<CustomListDto>> AddEntryAsync(User user, Guid listId, AddListEntryRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableLists) return LibraryOperationResult<CustomListDto>.Forbidden("Lists are disabled.");

        BaseItem? item = request.ItemId.HasValue && request.ItemId.Value != Guid.Empty
            ? _library.GetItemById<BaseItem>(request.ItemId.Value, user)
            : null;

        var title = NormalizeText(request.Title, 180) ?? item?.Name;
        if (string.IsNullOrEmpty(title)) return LibraryOperationResult<CustomListDto>.BadRequest("Title or accessible ItemId is required.");

        var tmdb = request.TmdbId;
        if (!tmdb.HasValue && item is not null && item.ProviderIds.TryGetValue("Tmdb", out var raw) && int.TryParse(raw, out var parsed))
        {
            tmdb = parsed;
        }

        var forbidden = false;
        var limitExceeded = false;
        var smartNotEditable = false;

        var updated = await _store.MutateAsync(listId, list =>
        {
            if (!CanEditEntries(list, user)) { forbidden = true; return false; }
            if (list.Kind == "Smart") { smartNotEditable = true; return false; }
            if (list.Entries.Count >= cfg.GetEffectiveMaxEntries()) { limitExceeded = true; return false; }

            list.Entries.Add(new ListEntryDto
            {
                EntryId = Guid.NewGuid(),
                ItemId = item?.Id ?? request.ItemId,
                Title = title,
                ReleaseYear = request.ReleaseYear ?? item?.ProductionYear,
                UniverseTime = NormalizeText(request.UniverseTime, 60),
                TmdbId = tmdb,
                IsSeries = request.IsSeries || item?.GetBaseItemKind() == BaseItemKind.Series,
                ItemType = item?.GetBaseItemKind().ToString() ?? (request.IsSeries ? "Series" : "Movie"),
                Note = NormalizeText(request.Note, 240)
            });
            list.UpdatedAtUtc = _time.GetUtcNow();
            return true;
        }, ct).ConfigureAwait(false);

        if (updated is null) return LibraryOperationResult<CustomListDto>.NotFound("List not found.");
        if (forbidden) return LibraryOperationResult<CustomListDto>.Forbidden("List is read-only.");
        if (smartNotEditable) return LibraryOperationResult<CustomListDto>.BadRequest("Smart lists are populated dynamically.");
        if (limitExceeded) return LibraryOperationResult<CustomListDto>.BadRequest("Maximum entry limit reached.");
        return LibraryOperationResult<CustomListDto>.Ok(Map(updated, user));
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<CustomListDto>> RemoveEntryAsync(User user, Guid listId, Guid entryId, CancellationToken ct)
    {
        var forbidden = false;
        var updated = await _store.MutateAsync(listId, list =>
        {
            if (!CanEditEntries(list, user)) { forbidden = true; return false; }
            var removed = list.Entries.RemoveAll(e => e.EntryId == entryId);
            if (removed > 0) list.UpdatedAtUtc = _time.GetUtcNow();
            return removed > 0;
        }, ct).ConfigureAwait(false);

        if (updated is null) return LibraryOperationResult<CustomListDto>.NotFound("List not found.");
        if (forbidden) return LibraryOperationResult<CustomListDto>.Forbidden("List is read-only.");
        return LibraryOperationResult<CustomListDto>.Ok(Map(updated, user));
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<CustomListDto>> ReorderEntriesAsync(User user, Guid listId, ReorderListEntriesRequest request, CancellationToken ct)
    {
        var forbidden = false;
        var updated = await _store.MutateAsync(listId, list =>
        {
            if (!CanEditEntries(list, user)) { forbidden = true; return false; }
            var byId = list.Entries.ToDictionary(e => e.EntryId);
            var reordered = new List<ListEntryDto>();
            foreach (var id in request.OrderedEntryIds ?? [])
            {
                if (byId.Remove(id, out var entry)) reordered.Add(entry);
            }

            reordered.AddRange(byId.Values);
            list.Entries = reordered;
            list.UpdatedAtUtc = _time.GetUtcNow();
            return true;
        }, ct).ConfigureAwait(false);

        if (updated is null) return LibraryOperationResult<CustomListDto>.NotFound("List not found.");
        if (forbidden) return LibraryOperationResult<CustomListDto>.Forbidden("List is read-only.");
        return LibraryOperationResult<CustomListDto>.Ok(Map(updated, user));
    }

    /// <inheritdoc />
    public async Task<LibraryOperationResult<ResolvedListDto>> ResolveListAsync(User user, Guid listId, CancellationToken ct)
    {
        if (!_config.Current.EnableLists) return LibraryOperationResult<ResolvedListDto>.Forbidden("Lists are disabled.");
        var list = await _store.GetByIdAsync(listId, ct).ConfigureAwait(false);
        if (list is null || !CanView(list, user)) return LibraryOperationResult<ResolvedListDto>.NotFound("List not found.");

        IReadOnlyList<ResolvedListEntryDto> resolved;
        if (list.Kind == "Smart")
        {
            if (!_config.Current.EnableSmartLists)
                return LibraryOperationResult<ResolvedListDto>.Forbidden("Smart lists are disabled.");
            resolved = _smartEvaluator.Evaluate(user, list.SmartFilter ?? new SmartListFilterDto());
        }
        else
        {
            resolved = ResolveStaticEntries(user, list.Entries);
        }

        return LibraryOperationResult<ResolvedListDto>.Ok(new ResolvedListDto
        {
            List = Map(list, user),
            ResolvedEntries = resolved,
            AvailableCount = resolved.Count(r => r.IsAvailable),
            PlayedCount = resolved.Count(r => r.IsPlayed)
        });
    }

    private IReadOnlyList<ResolvedListEntryDto> ResolveStaticEntries(User user, List<ListEntryDto> entries)
    {
        // Pre-index accessible movies/series by TMDB ID once when any entry uses TmdbId without ItemId
        Dictionary<(bool IsSeries, int TmdbId), BaseItem>? tmdbLookup = null;
        if (entries.Any(e => e.TmdbId.HasValue))
        {
            var pool = _library.GetItemList(new InternalItemsQuery(user)
            {
                IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
                Recursive = true
            });
            tmdbLookup = [];
            foreach (var item in pool)
            {
                if (item.ProviderIds.TryGetValue("Tmdb", out var raw) && int.TryParse(raw, out var tid))
                {
                    tmdbLookup.TryAdd((item.GetBaseItemKind() == BaseItemKind.Series, tid), item);
                }
            }
        }

        var result = new List<ResolvedListEntryDto>(entries.Count);
        foreach (var entry in entries)
        {
            BaseItem? match = null;
            if (entry.ItemId.HasValue && entry.ItemId.Value != Guid.Empty)
            {
                match = _library.GetItemById<BaseItem>(entry.ItemId.Value, user);
            }

            if (match is null && entry.TmdbId.HasValue && tmdbLookup is not null)
            {
                tmdbLookup.TryGetValue((entry.IsSeries, entry.TmdbId.Value), out match);
            }

            var played = match is not null && _userData.GetUserData(user, match)?.Played == true;
            result.Add(new ResolvedListEntryDto
            {
                Entry = entry,
                ResolvedItemId = match?.Id,
                ResolvedName = match?.Name,
                ResolvedItemType = match?.GetBaseItemKind().ToString(),
                IsAvailable = match is not null,
                IsPlayed = played
            });
        }

        return result;
    }

    private CustomListDto Map(CustomListRecord r, User viewer) => new()
    {
        Id = r.Id,
        Name = r.Name,
        Description = r.Description,
        Kind = r.Kind,
        Visibility = r.Visibility,
        OwnerUserId = r.OwnerUserId,
        OwnerUserName = _users.GetUserById(r.OwnerUserId)?.Username ?? "Unbekannt",
        EntryCount = r.Entries.Count,
        Entries = r.Entries,
        SmartFilter = r.SmartFilter,
        UpdatedAtUtc = r.UpdatedAtUtc,
        CanEdit = CanEditEntries(r, viewer),
        CanDelete = CanManage(r, viewer)
    };

    private static bool CanView(CustomListRecord l, User u) =>
        l.OwnerUserId == u.Id || l.Visibility is "SharedReadOnly" or "Collaborative" || u.HasPermission(PermissionKind.IsAdministrator);

    private static bool CanEditEntries(CustomListRecord l, User u) =>
        l.OwnerUserId == u.Id || l.Visibility == "Collaborative" || u.HasPermission(PermissionKind.IsAdministrator);

    private static bool CanManage(CustomListRecord l, User u) =>
        l.OwnerUserId == u.Id || u.HasPermission(PermissionKind.IsAdministrator);

    private static string NormalizeKind(string? raw) =>
        raw?.Trim() switch
        {
            var k when string.Equals(k, "Timeline", StringComparison.OrdinalIgnoreCase) => "Timeline",
            var k when string.Equals(k, "Smart", StringComparison.OrdinalIgnoreCase) => "Smart",
            _ => "Custom"
        };

    private static string NormalizeVisibility(string? raw) =>
        raw?.Trim() switch
        {
            var v when string.Equals(v, "SharedReadOnly", StringComparison.OrdinalIgnoreCase) => "SharedReadOnly",
            var v when string.Equals(v, "Collaborative", StringComparison.OrdinalIgnoreCase) => "Collaborative",
            _ => "Private"
        };

    private static List<ListEntryDto> NormalizeEntries(IReadOnlyList<ListEntryDto>? entries, int max)
    {
        if (entries is null || entries.Count == 0) return [];
        return entries.Take(max).Select(e => new ListEntryDto
        {
            EntryId = e.EntryId == Guid.Empty ? Guid.NewGuid() : e.EntryId,
            ItemId = e.ItemId,
            Title = NormalizeText(e.Title, 180) ?? "Unbenannt",
            ReleaseYear = e.ReleaseYear,
            UniverseTime = NormalizeText(e.UniverseTime, 60),
            TmdbId = e.TmdbId,
            IsSeries = e.IsSeries,
            ItemType = e.ItemType,
            Note = NormalizeText(e.Note, 240)
        }).ToList();
    }

    private static string? NormalizeText(string? raw, int max)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var t = raw.Trim();
        return t.Length > max ? t[..max] : t;
    }
}
