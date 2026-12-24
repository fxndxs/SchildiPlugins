namespace Jellyfin.Plugin.SchildiConnect.Models;

/// <summary>Payload for <c>POST /SchildiConnect/Releases</c>.</summary>
public sealed class LockReleaseRequest
{
    /// <summary>Gets or sets the movie, series, season, or episode to lock.</summary>
    public Guid ItemId { get; set; }
}

/// <summary>Payload for <c>PUT /SchildiConnect/Releases/LockNewItems</c>.</summary>
public sealed class LockNewItemsRequest
{
    /// <summary>Gets or sets whether new titles are locked from now on.</summary>
    public bool Enabled { get; set; }
}

/// <summary>A title that only administrators and release managers see until its code is scanned.</summary>
public sealed class ReleaseDto
{
    /// <summary>Gets or sets the secret unlock code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets the relative page path (/SchildiConnect/u/{code}) that belongs in the QR code.</summary>
    public string UnlockPath { get; set; } = string.Empty;

    /// <summary>Gets or sets the full public URL when configured.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>Gets or sets the item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets item metadata.</summary>
    public SharedItemSummaryDto Item { get; set; } = new();

    /// <summary>Gets or sets when the title was locked.</summary>
    public DateTimeOffset LockedAtUtc { get; set; }
}

/// <summary>Result of unlocking a title from the app.</summary>
public sealed class ReleaseUnlockDto
{
    /// <summary>Gets or sets the unlocked item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets whether somebody else had already unlocked it.</summary>
    public bool AlreadyUnlocked { get; set; }

    /// <summary>Gets or sets whether the title stays hidden because its series or season is locked as well.</summary>
    public bool StillHidden { get; set; }
}
