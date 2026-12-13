namespace Jellyfin.Plugin.SchildiSocial.Models;

/// <summary>Personal or shared timestamped scene moment (favorite scene, demo, quote, post-credits, audiobook bookmark).</summary>
public sealed class SceneMomentDto
{
    /// <summary>Gets or sets moment ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets optional item name (populated for DemoReel).</summary>
    public string? ItemName { get; set; }

    /// <summary>Gets or sets optional item type (populated for DemoReel).</summary>
    public string? ItemType { get; set; }

    /// <summary>Gets or sets authoring user.</summary>
    public SocialUserDto Author { get; set; } = new();

    /// <summary>Gets or sets moment title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets optional description/note.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets start position in Jellyfin ticks.</summary>
    public long StartPositionTicks { get; set; }

    /// <summary>Gets or sets optional end position in Jellyfin ticks (useful for demo loops/clips).</summary>
    public long? EndPositionTicks { get; set; }

    /// <summary>Gets or sets category (FavoriteScene, Quote, HomeTheaterDemo, PostCredits, AudiobookBookmark).</summary>
    public string Category { get; set; } = "FavoriteScene";

    /// <summary>Gets or sets whether the moment contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets whether this moment is shared with other server users.</summary>
    public bool IsShared { get; set; }

    /// <summary>Gets or sets creation timestamp.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets whether caller owns this moment.</summary>
    public bool IsOwnMoment { get; set; }

    /// <summary>Gets or sets whether caller may edit/delete.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>Custom chapter label overlay without remuxing media files.</summary>
public sealed class ChapterLabelDto
{
    /// <summary>Gets or sets 0-based chapter index.</summary>
    public int ChapterIndex { get; set; }

    /// <summary>Gets or sets custom chapter display title.</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>Combined moments, post-credits alert info, and chapter labels for an item.</summary>
public sealed class ItemMomentsResponseDto
{
    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets visible moments ordered by start timestamp.</summary>
    public IReadOnlyList<SceneMomentDto> Moments { get; set; } = [];

    /// <summary>Gets or sets whether at least one PostCredits moment exists for this item.</summary>
    public bool HasPostCredits { get; set; }

    /// <summary>Gets or sets earliest post-credits start position in ticks, if any.</summary>
    public long? FirstPostCreditsTicks { get; set; }

    /// <summary>Gets or sets custom chapter name overlays for this item.</summary>
    public IReadOnlyList<ChapterLabelDto> ChapterLabels { get; set; } = [];
}

/// <summary>Payload for creating or updating a scene moment.</summary>
public sealed class SaveMomentRequest
{
    /// <summary>Gets or sets moment title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets optional note.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets start position in ticks.</summary>
    public long StartPositionTicks { get; set; }

    /// <summary>Gets or sets optional end position in ticks.</summary>
    public long? EndPositionTicks { get; set; }

    /// <summary>Gets or sets category (FavoriteScene, Quote, HomeTheaterDemo, PostCredits, AudiobookBookmark).</summary>
    public string Category { get; set; } = "FavoriteScene";

    /// <summary>Gets or sets whether this moment contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets whether to share with other server users.</summary>
    public bool IsShared { get; set; } = true;
}

/// <summary>Payload for setting custom chapter labels on an item.</summary>
public sealed class SetChapterLabelsRequest
{
    /// <summary>Gets or sets chapter labels.</summary>
    public IReadOnlyList<ChapterLabelDto> Labels { get; set; } = [];
}

/// <summary>Shared book-club quote for SchildiBooks.</summary>
public sealed class BookQuoteDto
{
    /// <summary>Gets or sets quote ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets book item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets quoting user.</summary>
    public SocialUserDto Author { get; set; } = new();

    /// <summary>Gets or sets quoted passage text.</summary>
    public string QuoteText { get; set; } = string.Empty;

    /// <summary>Gets or sets optional reader commentary.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets optional chapter/page location label.</summary>
    public string? LocationLabel { get; set; }

    /// <summary>Gets or sets whether the quote contains spoilers.</summary>
    public bool IsSpoiler { get; set; }

    /// <summary>Gets or sets creation time.</summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>Gets or sets whether caller may delete.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>Payload for sharing a book-club quote.</summary>
public sealed class CreateBookQuoteRequest
{
    /// <summary>Gets or sets quoted passage.</summary>
    public string QuoteText { get; set; } = string.Empty;

    /// <summary>Gets or sets optional commentary.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets optional location label (e.g. "Kapitel 4 · S. 82").</summary>
    public string? LocationLabel { get; set; }

    /// <summary>Gets or sets whether this quote contains spoilers.</summary>
    public bool IsSpoiler { get; set; }
}
