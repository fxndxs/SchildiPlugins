namespace Jellyfin.Plugin.SchildiRating.Storage;

/// <summary>
/// Persisted representation of a user comment on a Jellyfin item.
/// </summary>
public sealed class CommentRecord
{
    /// <summary>
    /// Gets or sets the unique comment ID.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin item ID.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the author's Jellyfin user ID.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the comment text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether the comment contains spoilers.
    /// </summary>
    public bool IsSpoiler { get; set; }

    /// <summary>
    /// Gets or sets the UTC creation timestamp.
    /// </summary>
    public DateTimeOffset CreatedAtUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC last-modified timestamp, if edited.
    /// </summary>
    public DateTimeOffset? UpdatedAtUtc { get; set; }

    /// <summary>
    /// Creates a shallow clone of this record.
    /// </summary>
    /// <returns>Cloned record.</returns>
    public CommentRecord Clone() => new()
    {
        Id = Id,
        ItemId = ItemId,
        UserId = UserId,
        Text = Text,
        IsSpoiler = IsSpoiler,
        CreatedAtUtc = CreatedAtUtc,
        UpdatedAtUtc = UpdatedAtUtc
    };
}
