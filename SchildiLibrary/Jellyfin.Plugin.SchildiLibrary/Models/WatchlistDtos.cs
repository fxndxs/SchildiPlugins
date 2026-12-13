namespace Jellyfin.Plugin.SchildiLibrary.Models;

/// <summary>Single item on a user's dedicated watchlist ("Später schauen").</summary>
public sealed class WatchlistItemDto
{
    /// <summary>Gets or sets item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets Jellyfin item type (Movie, Series, Book, MusicAlbum, etc.).</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets optional production year.</summary>
    public int? ProductionYear { get; set; }

    /// <summary>Gets or sets optional runtime in ticks.</summary>
    public long? RunTimeTicks { get; set; }

    /// <summary>Gets or sets when the item was added to the watchlist.</summary>
    public DateTimeOffset AddedAtUtc { get; set; }

    /// <summary>Gets or sets whether the caller has already played this item.</summary>
    public bool IsPlayed { get; set; }
}

/// <summary>Watchlist response returned by <c>GET /SchildiLibrary/Watchlist</c>.</summary>
public sealed class WatchlistResponseDto
{
    /// <summary>Gets or sets accessible watchlist items ordered newest first.</summary>
    public IReadOnlyList<WatchlistItemDto> Items { get; set; } = [];

    /// <summary>Gets or sets total count.</summary>
    public int TotalRecordCount { get; set; }
}
