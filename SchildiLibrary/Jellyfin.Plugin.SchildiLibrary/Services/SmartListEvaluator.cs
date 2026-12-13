using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiLibrary.Models;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiLibrary.Services;

/// <summary>Evaluates dynamic Smart list filters using stable Jellyfin 12.4/13 <see cref="InternalItemsQuery"/> properties.</summary>
public interface ISmartListEvaluator
{
    /// <summary>Executes <paramref name="filter"/> for <paramref name="user"/> and returns resolved entries.</summary>
    IReadOnlyList<ResolvedListEntryDto> Evaluate(User user, SmartListFilterDto filter);
}

/// <summary>Implementation of <see cref="ISmartListEvaluator"/>.</summary>
public sealed class SmartListEvaluator : ISmartListEvaluator
{
    private readonly ILibraryManager _library;
    private readonly IUserDataManager _userData;

    /// <summary>Initializes a new instance of <see cref="SmartListEvaluator"/>.</summary>
    public SmartListEvaluator(ILibraryManager library, IUserDataManager userData)
    {
        _library = library;
        _userData = userData;
    }

    /// <inheritdoc />
    public IReadOnlyList<ResolvedListEntryDto> Evaluate(User user, SmartListFilterDto filter)
    {
        var kinds = (filter.IncludeItemTypes ?? ["Movie"])
            .Select(s => Enum.TryParse<BaseItemKind>(s, true, out var k) ? (BaseItemKind?)k : null)
            .Where(k => k.HasValue)
            .Select(k => k!.Value)
            .Distinct()
            .ToArray();

        if (kinds.Length == 0) kinds = [BaseItemKind.Movie];

        var limit = Math.Clamp(filter.Limit, 5, 100);
        var query = new InternalItemsQuery(user)
        {
            IncludeItemTypes = kinds,
            Recursive = true,
            IsPlayed = filter.UnplayedOnly ? false : null,
            IsFavorite = filter.FavoritesOnly ? true : null,
            Genres = filter.Genres?.Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g.Trim()).ToArray() ?? [],
            Limit = limit * 2
        };

        var items = _library.GetItemList(query);
        var maxTicks = filter.MaxRuntimeMinutes is > 0 ? TimeSpan.FromMinutes(filter.MaxRuntimeMinutes.Value).Ticks : (long?)null;

        IEnumerable<BaseItem> filtered = items.Where(item =>
        {
            if (filter.MinYear.HasValue && (item.ProductionYear ?? 0) < filter.MinYear.Value) return false;
            if (filter.MaxYear.HasValue && (item.ProductionYear ?? int.MaxValue) > filter.MaxYear.Value) return false;
            if (maxTicks.HasValue && item.RunTimeTicks is > 0 && item.RunTimeTicks.Value > maxTicks.Value) return false;
            if (filter.MinCommunityRating.HasValue && (item.CommunityRating ?? 0f) < filter.MinCommunityRating.Value) return false;
            return true;
        });

        filtered = (filter.SortBy ?? "CommunityRating") switch
        {
            "Name" => filter.SortDescending ? filtered.OrderByDescending(i => i.Name) : filtered.OrderBy(i => i.Name),
            "PremiereDate" => filter.SortDescending ? filtered.OrderByDescending(i => i.ProductionYear ?? 0) : filtered.OrderBy(i => i.ProductionYear ?? 0),
            "DateCreated" => filter.SortDescending ? filtered.OrderByDescending(i => i.DateCreated) : filtered.OrderBy(i => i.DateCreated),
            "Random" => filtered.OrderBy(_ => Random.Shared.Next()),
            _ => filter.SortDescending ? filtered.OrderByDescending(i => i.CommunityRating ?? 0f) : filtered.OrderBy(i => i.CommunityRating ?? 0f)
        };

        var page = filtered.Take(limit).ToList();
        var batchUserData = _userData.GetUserDataBatch(page, user);

        return page.Select(item =>
        {
            var kind = item.GetBaseItemKind();
            int? tmdb = item.ProviderIds.TryGetValue("Tmdb", out var raw) && int.TryParse(raw, out var id) ? id : null;
            var played = batchUserData is not null && batchUserData.TryGetValue(item.Id, out var ud) && ud?.Played == true;

            return new ResolvedListEntryDto
            {
                Entry = new ListEntryDto
                {
                    EntryId = item.Id,
                    ItemId = item.Id,
                    Title = item.Name ?? string.Empty,
                    ReleaseYear = item.ProductionYear,
                    TmdbId = tmdb,
                    IsSeries = kind == BaseItemKind.Series,
                    ItemType = kind.ToString()
                },
                ResolvedItemId = item.Id,
                ResolvedName = item.Name,
                ResolvedItemType = kind.ToString(),
                IsAvailable = true,
                IsPlayed = played
            };
        }).ToList();
    }
}
