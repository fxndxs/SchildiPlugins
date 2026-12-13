using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Storage;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.SchildiSocial.Services;

/// <summary>Manages personal/shared scene moments (Kaleidescape, post-credits, demos), chapter labels, and book-club quotes.</summary>
public interface IMomentService
{
    /// <summary>Gets moments, post-credits metadata, and custom chapter labels for an item.</summary>
    Task<SocialOperationResult<ItemMomentsResponseDto>> GetItemMomentsAsync(User user, Guid itemId, CancellationToken ct);

    /// <summary>Creates a scene moment on an accessible item.</summary>
    Task<SocialOperationResult<SceneMomentDto>> CreateMomentAsync(User user, Guid itemId, SaveMomentRequest request, CancellationToken ct);

    /// <summary>Updates a moment owned by the caller.</summary>
    Task<SocialOperationResult<SceneMomentDto>> UpdateMomentAsync(User user, Guid momentId, SaveMomentRequest request, CancellationToken ct);

    /// <summary>Deletes a moment.</summary>
    Task<SocialOperationResult<bool>> DeleteMomentAsync(User user, Guid momentId, CancellationToken ct);

    /// <summary>Replaces custom chapter name overlays for an item (admin only).</summary>
    Task<SocialOperationResult<IReadOnlyList<ChapterLabelDto>>> SetChapterLabelsAsync(User user, Guid itemId, SetChapterLabelsRequest request, CancellationToken ct);

    /// <summary>Returns all accessible HomeTheaterDemo moments across the server.</summary>
    Task<IReadOnlyList<SceneMomentDto>> GetDemoReelAsync(User user, CancellationToken ct);

    /// <summary>Gets shared book-club quotes for an accessible book.</summary>
    Task<SocialOperationResult<IReadOnlyList<BookQuoteDto>>> GetBookQuotesAsync(User user, Guid itemId, CancellationToken ct);

    /// <summary>Creates a shared book-club quote.</summary>
    Task<SocialOperationResult<BookQuoteDto>> CreateBookQuoteAsync(User user, Guid itemId, CreateBookQuoteRequest request, CancellationToken ct);

    /// <summary>Deletes a book-club quote.</summary>
    Task<SocialOperationResult<bool>> DeleteBookQuoteAsync(User user, Guid quoteId, CancellationToken ct);
}

/// <summary>Implementation of <see cref="IMomentService"/>.</summary>
public sealed class MomentService : IMomentService
{
    private static readonly HashSet<string> ValidCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "FavoriteScene", "Quote", "HomeTheaterDemo", "PostCredits", "AudiobookBookmark"
    };

    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IMomentStore _store;
    private readonly ISocialConfigurationProvider _config;
    private readonly TimeProvider _time;

    /// <summary>Initializes a new instance of <see cref="MomentService"/>.</summary>
    public MomentService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IMomentStore store,
        ISocialConfigurationProvider config)
        : this(userManager, libraryManager, store, config, TimeProvider.System)
    {
    }

    internal MomentService(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IMomentStore store,
        ISocialConfigurationProvider config,
        TimeProvider time)
    {
        _userManager = userManager;
        _libraryManager = libraryManager;
        _store = store;
        _config = config;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<ItemMomentsResponseDto>> GetItemMomentsAsync(User user, Guid itemId, CancellationToken ct)
    {
        if (!_config.Current.EnableMoments) return SocialOperationResult<ItemMomentsResponseDto>.Forbidden("Moments are disabled.");
        var item = _libraryManager.GetItemById<BaseItem>(itemId, user);
        if (item is null) return SocialOperationResult<ItemMomentsResponseDto>.NotFound("Item not found.");

        var moments = (await _store.GetMomentsForItemAsync(item.Id, user.Id, ct).ConfigureAwait(false))
            .Select(m => MapMoment(m, user, item))
            .ToList();
        var postCredits = moments
            .Where(m => string.Equals(m.Category, "PostCredits", StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.StartPositionTicks)
            .FirstOrDefault();
        var chapters = (await _store.GetChapterLabelsAsync(item.Id, ct).ConfigureAwait(false))
            .OrderBy(kvp => kvp.Key)
            .Select(kvp => new ChapterLabelDto { ChapterIndex = kvp.Key, Name = kvp.Value })
            .ToList();

        return SocialOperationResult<ItemMomentsResponseDto>.Ok(new ItemMomentsResponseDto
        {
            ItemId = item.Id,
            Moments = moments,
            HasPostCredits = postCredits is not null,
            FirstPostCreditsTicks = postCredits?.StartPositionTicks,
            ChapterLabels = chapters
        });
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<SceneMomentDto>> CreateMomentAsync(User user, Guid itemId, SaveMomentRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableMoments) return SocialOperationResult<SceneMomentDto>.Forbidden("Moments are disabled.");
        var item = _libraryManager.GetItemById<BaseItem>(itemId, user);
        if (item is null) return SocialOperationResult<SceneMomentDto>.NotFound("Item not found.");

        var title = SocialHelper.NormalizeText(request.Title, 140);
        if (string.IsNullOrEmpty(title)) return SocialOperationResult<SceneMomentDto>.BadRequest("Title is required.");
        if (request.StartPositionTicks < 0) return SocialOperationResult<SceneMomentDto>.BadRequest("StartPositionTicks must be >= 0.");

        var category = ValidCategories.Contains(request.Category ?? string.Empty) ? request.Category!.Trim() : "FavoriteScene";
        var record = new SceneMomentRecord
        {
            Id = Guid.NewGuid(),
            ItemId = item.Id,
            UserId = user.Id,
            Title = title,
            Note = SocialHelper.NormalizeText(request.Note, cfg.GetEffectiveMaxCommentLength()),
            StartPositionTicks = request.StartPositionTicks,
            EndPositionTicks = request.EndPositionTicks > request.StartPositionTicks ? request.EndPositionTicks : null,
            Category = category,
            IsSpoiler = request.IsSpoiler,
            IsShared = request.IsShared,
            CreatedAtUtc = _time.GetUtcNow()
        };

        await _store.AddMomentAsync(record, ct).ConfigureAwait(false);
        return SocialOperationResult<SceneMomentDto>.Ok(MapMoment(record, user, item));
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<SceneMomentDto>> UpdateMomentAsync(User user, Guid momentId, SaveMomentRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableMoments) return SocialOperationResult<SceneMomentDto>.Forbidden("Moments are disabled.");
        var title = SocialHelper.NormalizeText(request.Title, 140);
        if (string.IsNullOrEmpty(title)) return SocialOperationResult<SceneMomentDto>.BadRequest("Title is required.");
        var category = ValidCategories.Contains(request.Category ?? string.Empty) ? request.Category!.Trim() : "FavoriteScene";

        var updated = await _store.UpdateMomentAsync(momentId, user.Id, m =>
        {
            m.Title = title;
            m.Note = SocialHelper.NormalizeText(request.Note, cfg.GetEffectiveMaxCommentLength());
            m.StartPositionTicks = Math.Max(0, request.StartPositionTicks);
            m.EndPositionTicks = request.EndPositionTicks > m.StartPositionTicks ? request.EndPositionTicks : null;
            m.Category = category;
            m.IsSpoiler = request.IsSpoiler;
            m.IsShared = request.IsShared;
        }, ct).ConfigureAwait(false);

        if (updated is null) return SocialOperationResult<SceneMomentDto>.NotFound("Moment not found.");
        return SocialOperationResult<SceneMomentDto>.Ok(MapMoment(updated, user, _libraryManager.GetItemById<BaseItem>(updated.ItemId, user)));
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<bool>> DeleteMomentAsync(User user, Guid momentId, CancellationToken ct)
    {
        var ok = await _store.DeleteMomentAsync(momentId, user.Id, SocialHelper.IsAdmin(user), ct).ConfigureAwait(false);
        return ok ? SocialOperationResult<bool>.Ok(true) : SocialOperationResult<bool>.NotFound("Moment not found.");
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<IReadOnlyList<ChapterLabelDto>>> SetChapterLabelsAsync(User user, Guid itemId, SetChapterLabelsRequest request, CancellationToken ct)
    {
        if (!_config.Current.EnableMoments) return SocialOperationResult<IReadOnlyList<ChapterLabelDto>>.Forbidden("Moments are disabled.");
        if (!SocialHelper.IsAdmin(user)) return SocialOperationResult<IReadOnlyList<ChapterLabelDto>>.Forbidden("Administrator permission required.");
        if (_libraryManager.GetItemById<BaseItem>(itemId, user) is null)
            return SocialOperationResult<IReadOnlyList<ChapterLabelDto>>.NotFound("Item not found.");

        var dict = new Dictionary<int, string>();
        foreach (var l in request.Labels ?? [])
        {
            if (l.ChapterIndex < 0) continue;
            var name = SocialHelper.NormalizeText(l.Name, 120);
            if (!string.IsNullOrEmpty(name)) dict[l.ChapterIndex] = name;
        }

        await _store.SetChapterLabelsAsync(itemId, dict, ct).ConfigureAwait(false);
        var result = dict.OrderBy(k => k.Key).Select(k => new ChapterLabelDto { ChapterIndex = k.Key, Name = k.Value }).ToList();
        return SocialOperationResult<IReadOnlyList<ChapterLabelDto>>.Ok(result);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SceneMomentDto>> GetDemoReelAsync(User user, CancellationToken ct)
    {
        if (!_config.Current.EnableMoments) return [];
        var raw = await _store.GetDemoReelAsync(user.Id, ct).ConfigureAwait(false);
        var list = new List<SceneMomentDto>();
        foreach (var m in raw)
        {
            var item = _libraryManager.GetItemById<BaseItem>(m.ItemId, user);
            if (item is null) continue;
            list.Add(MapMoment(m, user, item));
        }

        return list;
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<IReadOnlyList<BookQuoteDto>>> GetBookQuotesAsync(User user, Guid itemId, CancellationToken ct)
    {
        if (!_config.Current.EnableBookQuotes) return SocialOperationResult<IReadOnlyList<BookQuoteDto>>.Forbidden("Book quotes are disabled.");
        if (_libraryManager.GetItemById<BaseItem>(itemId, user) is null)
            return SocialOperationResult<IReadOnlyList<BookQuoteDto>>.NotFound("Book not found.");

        var quotes = await _store.GetBookQuotesAsync(itemId, ct).ConfigureAwait(false);
        return SocialOperationResult<IReadOnlyList<BookQuoteDto>>.Ok(quotes.Select(q => MapQuote(q, user)).ToList());
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<BookQuoteDto>> CreateBookQuoteAsync(User user, Guid itemId, CreateBookQuoteRequest request, CancellationToken ct)
    {
        var cfg = _config.Current;
        if (!cfg.EnableBookQuotes) return SocialOperationResult<BookQuoteDto>.Forbidden("Book quotes are disabled.");
        if (_libraryManager.GetItemById<BaseItem>(itemId, user) is null)
            return SocialOperationResult<BookQuoteDto>.NotFound("Book not found.");

        var quoteText = SocialHelper.NormalizeText(request.QuoteText, cfg.GetEffectiveMaxCommentLength());
        if (string.IsNullOrEmpty(quoteText)) return SocialOperationResult<BookQuoteDto>.BadRequest("QuoteText is required.");

        var record = new BookQuoteRecord
        {
            Id = Guid.NewGuid(),
            ItemId = itemId,
            UserId = user.Id,
            QuoteText = quoteText,
            Note = SocialHelper.NormalizeText(request.Note, cfg.GetEffectiveMaxCommentLength()),
            LocationLabel = SocialHelper.NormalizeText(request.LocationLabel, 80),
            IsSpoiler = request.IsSpoiler,
            CreatedAtUtc = _time.GetUtcNow()
        };

        await _store.AddBookQuoteAsync(record, ct).ConfigureAwait(false);
        return SocialOperationResult<BookQuoteDto>.Ok(MapQuote(record, user));
    }

    /// <inheritdoc />
    public async Task<SocialOperationResult<bool>> DeleteBookQuoteAsync(User user, Guid quoteId, CancellationToken ct)
    {
        var ok = await _store.DeleteBookQuoteAsync(quoteId, user.Id, SocialHelper.IsAdmin(user), ct).ConfigureAwait(false);
        return ok ? SocialOperationResult<bool>.Ok(true) : SocialOperationResult<bool>.NotFound("Quote not found.");
    }

    private SceneMomentDto MapMoment(SceneMomentRecord r, User viewer, BaseItem? item)
    {
        var isOwn = r.UserId == viewer.Id;
        return new SceneMomentDto
        {
            Id = r.Id,
            ItemId = r.ItemId,
            ItemName = item?.Name,
            ItemType = item?.GetBaseItemKind().ToString(),
            Author = SocialHelper.ToUserDto(_userManager.GetUserById(r.UserId), r.UserId),
            Title = r.Title,
            Note = r.Note,
            StartPositionTicks = r.StartPositionTicks,
            EndPositionTicks = r.EndPositionTicks,
            Category = r.Category,
            IsSpoiler = r.IsSpoiler,
            IsShared = r.IsShared,
            CreatedAtUtc = r.CreatedAtUtc,
            IsOwnMoment = isOwn,
            CanDelete = isOwn || SocialHelper.IsAdmin(viewer)
        };
    }

    private BookQuoteDto MapQuote(BookQuoteRecord r, User viewer) => new()
    {
        Id = r.Id,
        ItemId = r.ItemId,
        Author = SocialHelper.ToUserDto(_userManager.GetUserById(r.UserId), r.UserId),
        QuoteText = r.QuoteText,
        Note = r.Note,
        LocationLabel = r.LocationLabel,
        IsSpoiler = r.IsSpoiler,
        CreatedAtUtc = r.CreatedAtUtc,
        CanDelete = r.UserId == viewer.Id || SocialHelper.IsAdmin(viewer)
    };
}
