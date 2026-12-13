namespace Jellyfin.Plugin.SchildiLibrary.Models;

/// <summary>Dynamic rule definition for a Smart list.</summary>
public sealed class SmartListFilterDto
{
    /// <summary>Gets or sets included item types (Movie, Series, Audio, MusicAlbum, Book, AudioBook).</summary>
    public IReadOnlyList<string> IncludeItemTypes { get; set; } = ["Movie"];

    /// <summary>Gets or sets optional genre filter (matches any).</summary>
    public IReadOnlyList<string> Genres { get; set; } = [];

    /// <summary>Gets or sets optional minimum release year.</summary>
    public int? MinYear { get; set; }

    /// <summary>Gets or sets optional maximum release year.</summary>
    public int? MaxYear { get; set; }

    /// <summary>Gets or sets optional maximum runtime in minutes.</summary>
    public int? MaxRuntimeMinutes { get; set; }

    /// <summary>Gets or sets optional minimum community rating (0–10).</summary>
    public float? MinCommunityRating { get; set; }

    /// <summary>Gets or sets whether to include only unplayed items.</summary>
    public bool UnplayedOnly { get; set; }

    /// <summary>Gets or sets whether to include only favorited items.</summary>
    public bool FavoritesOnly { get; set; }

    /// <summary>Gets or sets sort key (Name, PremiereDate, CommunityRating, DateCreated, Random).</summary>
    public string SortBy { get; set; } = "CommunityRating";

    /// <summary>Gets or sets descending sort flag.</summary>
    public bool SortDescending { get; set; } = true;

    /// <summary>Gets or sets max results (5–100).</summary>
    public int Limit { get; set; } = 40;
}

/// <summary>Single ordered entry inside a Timeline or Custom/Collaborative list.</summary>
public sealed class ListEntryDto
{
    /// <summary>Gets or sets stable entry ID.</summary>
    public Guid EntryId { get; set; }

    /// <summary>Gets or sets optional direct Jellyfin item ID.</summary>
    public Guid? ItemId { get; set; }

    /// <summary>Gets or sets title (always present, even when missing from the Jellyfin server).</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets optional release year.</summary>
    public int? ReleaseYear { get; set; }

    /// <summary>Gets or sets optional in-universe chronological label (e.g. "1943–1945", "2018 &amp; 2023").</summary>
    public string? UniverseTime { get; set; }

    /// <summary>Gets or sets optional TMDB ID for language-independent server matching.</summary>
    public int? TmdbId { get; set; }

    /// <summary>Gets or sets whether this entry refers to a Series rather than a Movie.</summary>
    public bool IsSeries { get; set; }

    /// <summary>Gets or sets optional item type hint (Movie, Series, Book, Audio).</summary>
    public string? ItemType { get; set; }

    /// <summary>Gets or sets optional note for this list entry.</summary>
    public string? Note { get; set; }
}

/// <summary>Resolved entry with live availability and watched progress for the calling user.</summary>
public sealed class ResolvedListEntryDto
{
    /// <summary>Gets or sets the original entry definition.</summary>
    public ListEntryDto Entry { get; set; } = new();

    /// <summary>Gets or sets resolved accessible Jellyfin item ID on this server (null if missing).</summary>
    public Guid? ResolvedItemId { get; set; }

    /// <summary>Gets or sets resolved server item name.</summary>
    public string? ResolvedName { get; set; }

    /// <summary>Gets or sets resolved item type.</summary>
    public string? ResolvedItemType { get; set; }

    /// <summary>Gets or sets whether this entry is available to the caller on the server.</summary>
    public bool IsAvailable { get; set; }

    /// <summary>Gets or sets whether the caller has marked this item as played.</summary>
    public bool IsPlayed { get; set; }
}

/// <summary>Summary of a Timeline, Custom, Collaborative, or Smart list.</summary>
public sealed class CustomListDto
{
    /// <summary>Gets or sets list ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets list display name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets optional description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets list kind: Timeline, Custom, or Smart.</summary>
    public string Kind { get; set; } = "Custom";

    /// <summary>Gets or sets sharing visibility: Private, SharedReadOnly, or Collaborative.</summary>
    public string Visibility { get; set; } = "Private";

    /// <summary>Gets or sets owner user ID.</summary>
    public Guid OwnerUserId { get; set; }

    /// <summary>Gets or sets owner display name.</summary>
    public string OwnerUserName { get; set; } = string.Empty;

    /// <summary>Gets or sets entry count (0 for Smart lists until resolved).</summary>
    public int EntryCount { get; set; }

    /// <summary>Gets or sets ordered entries for Timeline/Custom lists.</summary>
    public IReadOnlyList<ListEntryDto> Entries { get; set; } = [];

    /// <summary>Gets or sets filter specification when Kind is Smart.</summary>
    public SmartListFilterDto? SmartFilter { get; set; }

    /// <summary>Gets or sets last update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>Gets or sets whether caller can add/edit entries.</summary>
    public bool CanEdit { get; set; }

    /// <summary>Gets or sets whether caller can delete or change visibility.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>Resolved list payload returned by <c>GET /SchildiLibrary/Lists/{id}/Resolve</c>.</summary>
public sealed class ResolvedListDto
{
    /// <summary>Gets or sets list metadata.</summary>
    public CustomListDto List { get; set; } = new();

    /// <summary>Gets or sets resolved entries in display order.</summary>
    public IReadOnlyList<ResolvedListEntryDto> ResolvedEntries { get; set; } = [];

    /// <summary>Gets or sets how many entries are available on the server.</summary>
    public int AvailableCount { get; set; }

    /// <summary>Gets or sets how many entries the caller has already watched/finished.</summary>
    public int PlayedCount { get; set; }
}

/// <summary>Payload for creating or updating a list.</summary>
public sealed class SaveListRequest
{
    /// <summary>Gets or sets list name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets optional description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets list kind (Timeline, Custom, Smart).</summary>
    public string Kind { get; set; } = "Custom";

    /// <summary>Gets or sets visibility (Private, SharedReadOnly, Collaborative).</summary>
    public string Visibility { get; set; } = "Private";

    /// <summary>Gets or sets optional initial entries.</summary>
    public IReadOnlyList<ListEntryDto>? Entries { get; set; }

    /// <summary>Gets or sets optional Smart list filter.</summary>
    public SmartListFilterDto? SmartFilter { get; set; }
}

/// <summary>Payload for adding an entry to a list.</summary>
public sealed class AddListEntryRequest
{
    /// <summary>Gets or sets optional Jellyfin item ID.</summary>
    public Guid? ItemId { get; set; }

    /// <summary>Gets or sets title (auto-filled from ItemId when omitted).</summary>
    public string? Title { get; set; }

    /// <summary>Gets or sets optional release year.</summary>
    public int? ReleaseYear { get; set; }

    /// <summary>Gets or sets optional in-universe chronological label.</summary>
    public string? UniverseTime { get; set; }

    /// <summary>Gets or sets optional TMDB ID.</summary>
    public int? TmdbId { get; set; }

    /// <summary>Gets or sets whether this entry is a series.</summary>
    public bool IsSeries { get; set; }

    /// <summary>Gets or sets optional note.</summary>
    public string? Note { get; set; }
}

/// <summary>Payload for reordering entries inside a list.</summary>
public sealed class ReorderListEntriesRequest
{
    /// <summary>Gets or sets ordered entry IDs.</summary>
    public IReadOnlyList<Guid> OrderedEntryIds { get; set; } = [];
}
