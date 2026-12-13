using Jellyfin.Plugin.SchildiLibrary.Models;

namespace Jellyfin.Plugin.SchildiLibrary.Storage;

/// <summary>Persisted watchlist entry.</summary>
public sealed class WatchlistRecord
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets timestamp when added.</summary>
    public DateTimeOffset AddedAtUtc { get; set; }
}

/// <summary>Persisted Timeline, Custom, Collaborative, or Smart list.</summary>
public sealed class CustomListRecord
{
    /// <summary>Gets or sets list ID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets owner user ID.</summary>
    public Guid OwnerUserId { get; set; }

    /// <summary>Gets or sets list name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets optional description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets list kind (Timeline, Custom, Smart).</summary>
    public string Kind { get; set; } = "Custom";

    /// <summary>Gets or sets visibility (Private, SharedReadOnly, Collaborative).</summary>
    public string Visibility { get; set; } = "Private";

    /// <summary>Gets or sets ordered entries for Timeline/Custom lists.</summary>
    public List<ListEntryDto> Entries { get; set; } = [];

    /// <summary>Gets or sets filter definition for Smart lists.</summary>
    public SmartListFilterDto? SmartFilter { get; set; }

    /// <summary>Gets or sets last update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Persisted book highlights bucket keyed by UserId + BookItemId.</summary>
public sealed class BookHighlightsBucket
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets book item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets highlights (including tombstones).</summary>
    public List<BookHighlightDto> Highlights { get; set; } = [];
}

/// <summary>Persisted profile sync namespace record.</summary>
public sealed class ProfileNamespaceRecord
{
    /// <summary>Gets or sets user ID.</summary>
    public Guid UserId { get; set; }

    /// <summary>Gets or sets namespace key.</summary>
    public string Namespace { get; set; } = string.Empty;

    /// <summary>Gets or sets serialized JSON payload.</summary>
    public string RawJson { get; set; } = "{}";

    /// <summary>Gets or sets update timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
