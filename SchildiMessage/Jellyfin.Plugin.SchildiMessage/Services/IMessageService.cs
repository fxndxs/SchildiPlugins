using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiMessage.Models;

namespace Jellyfin.Plugin.SchildiMessage.Services;

/// <summary>
/// Core business logic for SchildiMessage direct recommendations, short share links, bridge resolution, and preferences.
/// </summary>
public interface IMessageService
{
    /// <summary>
    /// Returns plugin version, server identity, and active feature flags for client auto-discovery.
    /// </summary>
    MessagePluginInfoDto GetPluginInfo();

    /// <summary>
    /// Returns users on this server eligible to receive recommendations from <paramref name="currentUser"/>.
    /// When <paramref name="itemId"/> is specified, only users who have native Jellyfin access to that item are returned.
    /// </summary>
    Task<MessageOperationResult<IReadOnlyList<MessageUserDto>>> GetRecipientsAsync(
        User currentUser,
        Guid? itemId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Sends a media recommendation to one or more users on the same server.
    /// </summary>
    Task<MessageOperationResult<SendMessageResponseDto>> SendMessageAsync(
        User currentUser,
        SendMessageRequestDto request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the authenticated user's inbox (filtered to items currently visible to the user).
    /// </summary>
    Task<MessageListResponseDto> GetInboxAsync(
        User currentUser,
        bool unreadOnly,
        int startIndex,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns recommendations sent by the authenticated user.
    /// </summary>
    Task<MessageListResponseDto> GetSentAsync(
        User currentUser,
        int startIndex,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Marks a single inbox recommendation as read.
    /// </summary>
    Task<MessageOperationResult<DirectMessageDto>> MarkReadAsync(
        User currentUser,
        Guid messageId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Marks all unread inbox recommendations for <paramref name="currentUser"/> as read.
    /// </summary>
    Task<int> MarkAllReadAsync(User currentUser, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a message from the recipient's inbox, or recalls/deletes it when called by the sender or an administrator.
    /// </summary>
    Task<MessageOperationResult<bool>> DeleteMessageAsync(
        User currentUser,
        Guid messageId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Creates a short share link / QR code target for a visible item.
    /// </summary>
    Task<MessageOperationResult<ShareLinkDto>> CreateShareLinkAsync(
        User currentUser,
        CreateShareLinkRequestDto request,
        string? requestBaseUrl,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lists the authenticated user's active share links.
    /// </summary>
    Task<IReadOnlyList<ShareLinkDto>> GetMyShareLinksAsync(
        User currentUser,
        string? requestBaseUrl,
        CancellationToken cancellationToken);

    /// <summary>
    /// Resolves a share link code for an authenticated user after enforcing expiration and item access checks.
    /// </summary>
    Task<MessageOperationResult<ShareLinkDto>> ResolveShareLinkAsync(
        User currentUser,
        string code,
        string? requestBaseUrl,
        CancellationToken cancellationToken);

    /// <summary>
    /// Revokes a share link (creator or administrator).
    /// </summary>
    Task<MessageOperationResult<bool>> RevokeShareLinkAsync(
        User currentUser,
        string code,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns minimal, privacy-preserving data for the anonymous HTML bridge page (<c>/SchildiMessage/s/{code}</c>).
    /// Returns <see langword="null"/> if share links are disabled, the code does not exist, or the link has expired.
    /// </summary>
    Task<ShareBridgeViewModel?> GetShareBridgeAsync(string code, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the requesting user's effective messaging privacy preferences.
    /// </summary>
    Task<MessageUserPreferencesDto> GetUserPreferencesAsync(User currentUser, CancellationToken cancellationToken);

    /// <summary>
    /// Updates the requesting user's messaging privacy preferences (when allowed by server configuration).
    /// </summary>
    Task<MessageOperationResult<MessageUserPreferencesDto>> UpdateUserPreferencesAsync(
        User currentUser,
        UpdateMessageUserPreferencesRequestDto request,
        CancellationToken cancellationToken);
}
