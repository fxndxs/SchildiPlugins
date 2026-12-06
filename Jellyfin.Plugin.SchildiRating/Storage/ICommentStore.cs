namespace Jellyfin.Plugin.SchildiRating.Storage;

/// <summary>
/// Persistence abstraction for item comments.
/// </summary>
public interface ICommentStore
{
    /// <summary>
    /// Returns all comments for a single item.
    /// </summary>
    /// <param name="itemId">Jellyfin item ID.</param>
    /// <param name="newestFirst">If true, sorts newest comments first; otherwise oldest first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Comments for the item.</returns>
    Task<IReadOnlyList<CommentRecord>> GetByItemIdAsync(Guid itemId, bool newestFirst, CancellationToken cancellationToken);

    /// <summary>
    /// Returns comments grouped by item ID for a set of items.
    /// </summary>
    /// <param name="itemIds">Jellyfin item IDs.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Map of item ID to comments ordered newest first.</returns>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<CommentRecord>>> GetByItemIdsAsync(
        IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns comment counts keyed by item ID for a set of items.
    /// </summary>
    /// <param name="itemIds">Jellyfin item IDs.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Map of item ID to comment count.</returns>
    Task<IReadOnlyDictionary<Guid, int>> GetCountsByItemIdsAsync(
        IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns a single comment by its ID, or <c>null</c> if not found.
    /// </summary>
    /// <param name="commentId">Comment ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching comment record or null.</returns>
    Task<CommentRecord?> GetByIdAsync(Guid commentId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the most recent comments across all items, ordered newest first.
    /// </summary>
    /// <param name="maxResults">Maximum number of raw records to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Recent comment records.</returns>
    Task<IReadOnlyList<CommentRecord>> GetRecentAsync(int maxResults, CancellationToken cancellationToken);

    /// <summary>
    /// Adds and persists a new comment record.
    /// </summary>
    /// <param name="record">Comment record to add.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The persisted comment record.</returns>
    Task<CommentRecord> AddAsync(CommentRecord record, CancellationToken cancellationToken);

    /// <summary>
    /// Updates an existing comment's text and spoiler flag.
    /// </summary>
    /// <param name="commentId">Comment ID.</param>
    /// <param name="text">Updated comment text.</param>
    /// <param name="isSpoiler">Updated spoiler flag.</param>
    /// <param name="updatedAtUtc">Update timestamp.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated record, or <c>null</c> if not found.</returns>
    Task<CommentRecord?> UpdateAsync(
        Guid commentId,
        string text,
        bool isSpoiler,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a comment by ID.
    /// </summary>
    /// <param name="commentId">Comment ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><c>true</c> if a comment was deleted; otherwise <c>false</c>.</returns>
    Task<bool> DeleteAsync(Guid commentId, CancellationToken cancellationToken);
}
