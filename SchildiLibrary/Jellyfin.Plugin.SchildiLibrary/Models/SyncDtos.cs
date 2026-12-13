using System.Text.Json;

namespace Jellyfin.Plugin.SchildiLibrary.Models;

/// <summary>SchildiBooks highlight/note/bookmark record compatible with client-side tombstone CRDT merge.</summary>
public sealed class BookHighlightDto
{
    /// <summary>Gets or sets stable highlight UUID.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets book locator (EPUB CFI / chapter+offset / PDF page).</summary>
    public string Locator { get; set; } = string.Empty;

    /// <summary>Gets or sets highlighted excerpt text.</summary>
    public string Quote { get; set; } = string.Empty;

    /// <summary>Gets or sets optional reader note.</summary>
    public string Note { get; set; } = string.Empty;

    /// <summary>Gets or sets highlight color key (yellow, green, blue, pink, purple).</summary>
    public string Color { get; set; } = "yellow";

    /// <summary>Gets or sets optional chapter/page label for Markdown export.</summary>
    public string? ChapterTitle { get; set; }

    /// <summary>Gets or sets last modification UTC timestamp (used for conflict-free merge).</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }

    /// <summary>Gets or sets tombstone deletion flag.</summary>
    public bool Deleted { get; set; }
}

/// <summary>Payload for <c>POST /SchildiLibrary/Sync/Books/{itemId}/Highlights/Merge</c>.</summary>
public sealed class MergeBookHighlightsRequest
{
    /// <summary>Gets or sets client highlight records (including tombstones) to merge.</summary>
    public IReadOnlyList<BookHighlightDto> Highlights { get; set; } = [];
}

/// <summary>Merged highlights returned by server after CRDT reconciliation.</summary>
public sealed class MergeBookHighlightsResponseDto
{
    /// <summary>Gets or sets book item ID.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Gets or sets reconciled highlight records (including tombstones for multi-device propagation).</summary>
    public IReadOnlyList<BookHighlightDto> Highlights { get; set; } = [];
}

/// <summary>Per-user cross-device sync namespace payload (e.g. trackMemory, homeLayout, musicPresets).</summary>
public sealed class ProfileNamespaceDto
{
    /// <summary>Gets or sets namespace key.</summary>
    public string Namespace { get; set; } = string.Empty;

    /// <summary>Gets or sets arbitrary JSON payload stored for this namespace.</summary>
    public JsonElement Payload { get; set; }

    /// <summary>Gets or sets last update UTC timestamp.</summary>
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>Payload for <c>PUT /SchildiLibrary/Sync/Namespaces/{namespace}</c>.</summary>
public sealed class UpdateProfileNamespaceRequest
{
    /// <summary>Gets or sets JSON payload to persist.</summary>
    public JsonElement Payload { get; set; }
}
