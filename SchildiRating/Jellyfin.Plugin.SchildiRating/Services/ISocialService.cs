using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiRating.Models;

namespace Jellyfin.Plugin.SchildiRating.Services;

/// <summary>
/// Outcome status for service operations that can fail with HTTP-mappable errors.
/// </summary>
public enum SocialOperationStatus
{
    /// <summary>Operation succeeded.</summary>
    Ok,

    /// <summary>Requested entity was not found or is not visible to the current user.</summary>
    NotFound,

    /// <summary>Current user is not permitted to perform the operation.</summary>
    Forbidden,

    /// <summary>Input validation failed.</summary>
    BadRequest
}

/// <summary>
/// Represents the outcome of a service operation.
/// </summary>
/// <typeparam name="T">Payload type when successful.</typeparam>
public sealed class SocialOperationResult<T>
{
    private SocialOperationResult(SocialOperationStatus status, T? value, string? errorMessage)
    {
        Status = status;
        Value = value;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets the operation status.</summary>
    public SocialOperationStatus Status { get; }

    /// <summary>Gets the result value if successful.</summary>
    public T? Value { get; }

    /// <summary>Gets an error description if unsuccessful.</summary>
    public string? ErrorMessage { get; }

    /// <summary>Creates a successful result.</summary>
    public static SocialOperationResult<T> Ok(T value) => new(SocialOperationStatus.Ok, value, null);

    /// <summary>Creates a not-found result.</summary>
    public static SocialOperationResult<T> NotFound(string message) => new(SocialOperationStatus.NotFound, default, message);

    /// <summary>Creates a forbidden result.</summary>
    public static SocialOperationResult<T> Forbidden(string message) => new(SocialOperationStatus.Forbidden, default, message);

    /// <summary>Creates a bad-request result.</summary>
    public static SocialOperationResult<T> BadRequest(string message) => new(SocialOperationStatus.BadRequest, default, message);
}

/// <summary>
/// Core business service for SchildiRating features built on native Jellyfin APIs.
/// </summary>
public interface ISocialService
{
    /// <summary>
    /// Gets plugin capability metadata for client auto-discovery.
    /// </summary>
    SocialPluginInfoDto GetPluginInfo();

    /// <summary>
    /// Gets shared native favorites, likes, dislikes, and comments for a single visible item.
    /// </summary>
    Task<SocialOperationResult<ItemSocialResponseDto>> GetItemSocialAsync(
        User currentUser,
        Guid itemId,
        bool includeSelf,
        bool newestCommentsFirst,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets shared social summaries for multiple visible items in a single batched operation.
    /// </summary>
    Task<SocialOperationResult<BatchSocialResponseDto>> GetItemsBatchAsync(
        User currentUser,
        BatchSocialRequestDto request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets comments for a single visible item.
    /// </summary>
    Task<SocialOperationResult<IReadOnlyList<ItemCommentDto>>> GetItemCommentsAsync(
        User currentUser,
        Guid itemId,
        bool newestFirst,
        CancellationToken cancellationToken);

    /// <summary>
    /// Creates a new comment on a visible item.
    /// </summary>
    Task<SocialOperationResult<ItemCommentDto>> CreateCommentAsync(
        User currentUser,
        Guid itemId,
        CreateCommentRequestDto request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Updates an existing comment authored by the current user.
    /// </summary>
    Task<SocialOperationResult<ItemCommentDto>> UpdateCommentAsync(
        User currentUser,
        Guid commentId,
        UpdateCommentRequestDto request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a comment authored by the current user, or any comment if the current user is an administrator.
    /// </summary>
    Task<SocialOperationResult<bool>> DeleteCommentAsync(
        User currentUser,
        Guid commentId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets recent comments across the server filtered to items visible to the current user.
    /// </summary>
    Task<IReadOnlyList<RecentCommentDto>> GetRecentCommentsAsync(
        User currentUser,
        int limit,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets popular items across the server based on native Jellyfin favorites and likes,
    /// filtered to items visible to the current user.
    /// </summary>
    Task<IReadOnlyList<PopularItemDto>> GetPopularItemsAsync(
        User currentUser,
        int limit,
        IReadOnlyList<BaseItemKind>? includeItemTypes,
        bool includeSelf,
        CancellationToken cancellationToken);

    /// <summary>
    /// Gets the current user's effective sharing preferences.
    /// </summary>
    Task<UserSocialPreferencesDto> GetUserPreferencesAsync(
        User currentUser,
        CancellationToken cancellationToken);

    /// <summary>
    /// Updates the current user's sharing preferences if allowed by server configuration.
    /// </summary>
    Task<SocialOperationResult<UserSocialPreferencesDto>> UpdateUserPreferencesAsync(
        User currentUser,
        UpdateUserSocialPreferencesRequestDto request,
        CancellationToken cancellationToken);
}
