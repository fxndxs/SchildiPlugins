namespace Jellyfin.Plugin.SchildiConnect.Models;

/// <summary>Payload for <c>POST /SchildiConnect/Releases</c>.</summary>
public sealed class LockReleaseRequest
{
    /// <summary>Gets or sets the movie, series, season, or episode to lock.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets several titles to lock under one common code; used instead of <see cref="ItemId"/> (since 2.4).</summary>
    public IReadOnlyList<Guid>? ItemIds { get; set; }
}

/// <summary>Payload for <c>PUT /SchildiConnect/Releases/LockNewItems</c>.</summary>
public sealed class LockNewItemsRequest
{
    /// <summary>Gets or sets whether new titles are locked from now on.</summary>
    public bool Enabled { get; set; }
}

/// <summary>A code and the titles that only administrators and release managers see until it is scanned.</summary>
public sealed class ReleaseDto
{
    /// <summary>Gets or sets the secret unlock code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the relative page path (/SchildiConnect/u/{code}) that belongs in the QR code.</summary>
    public string UnlockPath { get; set; } = string.Empty;

    /// <summary>Gets or sets the full public URL when configured.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>Gets or sets the item ID; the first title if the code unlocks several.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets metadata of the (first) title.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets every title this code unlocks (since 2.4).</summary>
    public IReadOnlyList<SharedItemSummaryDto> Items { get; set; } = [];

    /// <summary>Gets or sets when the title was locked.</summary>
    public DateTimeOffset LockedAtUtc { get; set; }
}

/// <summary>Result of using a code.</summary>
public sealed class ReleaseUnlockDto
{
    /// <summary>Gets or sets the unlocked item ID; the first title if the code unlocked several.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets the scanned address if a public one is configured, so the app can redraw the same QR code (since 2.5).</summary>
    public string? PublicUrl { get; set; }

    /// <summary>Gets or sets how many titles share this code.</summary>
    public int TitleCount { get; set; }

    /// <summary>Gets or sets the titles behind the code, as far as the caller can open their libraries (since 2.5).</summary>
    public IReadOnlyList<SharedItemSummaryDto> Items { get; set; } = [];

    /// <summary>Gets or sets whether somebody else had already unlocked it.</summary>
    public bool AlreadyUnlocked { get; set; }

    /// <summary>Gets or sets whether the title stays hidden because its series or season is locked as well.</summary>
    public bool StillHidden { get; set; }
}
