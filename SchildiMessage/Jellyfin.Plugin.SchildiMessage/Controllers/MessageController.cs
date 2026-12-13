using System.Net.Mime;
using System.Security.Claims;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiMessage.Models;
using Jellyfin.Plugin.SchildiMessage.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiMessage.Controllers;

/// <summary>
/// Authenticated REST API for SchildiMessage under <c>/SchildiMessage/...</c>:
/// direct media recommendations, short share links, and per-user privacy preferences.
/// </summary>
[ApiController]
[Authorize]
[Route("SchildiMessage")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class MessageController : ControllerBase
{
    private readonly IMessageService _messageService;
    private readonly IAuthorizationContext _authorizationContext;
    private readonly IUserManager _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessageController"/> class.
    /// </summary>
    public MessageController(
        IMessageService messageService,
        IAuthorizationContext authorizationContext,
        IUserManager userManager)
    {
        _messageService = messageService;
        _authorizationContext = authorizationContext;
        _userManager = userManager;
    }

    /// <summary>
    /// Returns plugin version, server identity, and enabled feature flags for client auto-discovery.
    /// </summary>
    [HttpGet("Info")]
    [ProducesResponseType(typeof(MessagePluginInfoDto), StatusCodes.Status200OK)]
    public ActionResult<MessagePluginInfoDto> GetInfo()
    {
        return Ok(_messageService.GetPluginInfo());
    }

    /// <summary>
    /// Returns eligible recipient users on the server (optionally filtered to users who have access to <paramref name="itemId"/>).
    /// </summary>
    [HttpGet("Recipients")]
    [ProducesResponseType(typeof(IReadOnlyList<MessageUserDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<MessageUserDto>>> GetRecipients(
        [FromQuery] Guid? itemId = null,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .GetRecipientsAsync(currentUser, itemId, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Sends a media recommendation with optional note, spoiler flag, and start timestamp to one or more server users.
    /// </summary>
    [HttpPost("Messages")]
    [ProducesResponseType(typeof(SendMessageResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SendMessageResponseDto>> SendMessage(
        [FromBody] SendMessageRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .SendMessageAsync(currentUser, request, cancellationToken)
            .ConfigureAwait(false);

        if (result.Status == MessageOperationStatus.Ok && result.Value is not null)
        {
            return StatusCode(StatusCodes.Status201Created, result.Value);
        }

        return MapResult(result);
    }

    /// <summary>
    /// Returns the authenticated user's inbox recommendations.
    /// </summary>
    [HttpGet("Messages/Inbox")]
    [ProducesResponseType(typeof(MessageListResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MessageListResponseDto>> GetInbox(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int startIndex = 0,
        [FromQuery] int limit = 50,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var inbox = await _messageService
            .GetInboxAsync(currentUser, unreadOnly, startIndex, limit, cancellationToken)
            .ConfigureAwait(false);

        return Ok(inbox);
    }

    /// <summary>
    /// Returns recommendations sent by the authenticated user.
    /// </summary>
    [HttpGet("Messages/Sent")]
    [ProducesResponseType(typeof(MessageListResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MessageListResponseDto>> GetSent(
        [FromQuery] int startIndex = 0,
        [FromQuery] int limit = 50,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var sent = await _messageService
            .GetSentAsync(currentUser, startIndex, limit, cancellationToken)
            .ConfigureAwait(false);

        return Ok(sent);
    }

    /// <summary>
    /// Marks a single inbox recommendation as read.
    /// </summary>
    [HttpPost("Messages/{messageId:guid}/Read")]
    [ProducesResponseType(typeof(DirectMessageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DirectMessageDto>> MarkRead(
        [FromRoute] Guid messageId,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .MarkReadAsync(currentUser, messageId, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Marks all unread inbox recommendations for the authenticated user as read.
    /// </summary>
    [HttpPost("Messages/ReadAll")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult> MarkAllRead(
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var updatedCount = await _messageService
            .MarkAllReadAsync(currentUser, cancellationToken)
            .ConfigureAwait(false);

        return Ok(new { UpdatedCount = updatedCount });
    }

    /// <summary>
    /// Removes a recommendation from the recipient's inbox, or recalls/deletes it when called by the sender or an admin.
    /// </summary>
    [HttpDelete("Messages/{messageId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteMessage(
        [FromRoute] Guid messageId,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .DeleteMessageAsync(currentUser, messageId, cancellationToken)
            .ConfigureAwait(false);

        return MapNoContentResult(result);
    }

    /// <summary>
    /// Creates a privacy-preserving short share link / QR code target for an item.
    /// </summary>
    [HttpPost("Shares")]
    [ProducesResponseType(typeof(ShareLinkDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShareLinkDto>> CreateShareLink(
        [FromBody] CreateShareLinkRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .CreateShareLinkAsync(currentUser, request, BuildRequestBaseUrl(), cancellationToken)
            .ConfigureAwait(false);

        if (result.Status == MessageOperationStatus.Ok && result.Value is not null)
        {
            return StatusCode(StatusCodes.Status201Created, result.Value);
        }

        return MapResult(result);
    }

    /// <summary>
    /// Lists the authenticated user's active share links.
    /// </summary>
    [HttpGet("Shares")]
    [ProducesResponseType(typeof(IReadOnlyList<ShareLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ShareLinkDto>>> GetMyShareLinks(
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var shares = await _messageService
            .GetMyShareLinksAsync(currentUser, BuildRequestBaseUrl(), cancellationToken)
            .ConfigureAwait(false);

        return Ok(shares);
    }

    /// <summary>
    /// Resolves a share link code for an authenticated user after enforcing expiration and item permissions.
    /// </summary>
    [HttpGet("Shares/{code}")]
    [ProducesResponseType(typeof(ShareLinkDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShareLinkDto>> ResolveShareLink(
        [FromRoute] string code,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .ResolveShareLinkAsync(currentUser, code, BuildRequestBaseUrl(), cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Revokes a share link authored by the requesting user, or any share link when called by an administrator.
    /// </summary>
    [HttpDelete("Shares/{code}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> RevokeShareLink(
        [FromRoute] string code,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .RevokeShareLinkAsync(currentUser, code, cancellationToken)
            .ConfigureAwait(false);

        return MapNoContentResult(result);
    }

    /// <summary>
    /// Returns the requesting user's effective messaging privacy preferences.
    /// </summary>
    [HttpGet("Preferences")]
    [ProducesResponseType(typeof(MessageUserPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MessageUserPreferencesDto>> GetPreferences(
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var prefs = await _messageService
            .GetUserPreferencesAsync(currentUser, cancellationToken)
            .ConfigureAwait(false);

        return Ok(prefs);
    }

    /// <summary>
    /// Updates the requesting user's messaging privacy preferences (when allowed by server configuration).
    /// </summary>
    [HttpPut("Preferences")]
    [ProducesResponseType(typeof(MessageUserPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<MessageUserPreferencesDto>> UpdatePreferences(
        [FromBody] UpdateMessageUserPreferencesRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _messageService
            .UpdateUserPreferencesAsync(currentUser, request, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    private string? BuildRequestBaseUrl()
    {
        var request = HttpContext?.Request;
        if (request is null || !request.Host.HasValue || string.IsNullOrWhiteSpace(request.Scheme))
        {
            return null;
        }

        var pathBase = request.PathBase.HasValue ? request.PathBase.Value : string.Empty;
        return $"{request.Scheme}://{request.Host.Value}{pathBase}".TrimEnd('/');
    }

    private async Task<User?> ResolveCurrentUserAsync(Guid? apiKeyUserId)
    {
        var authInfo = await _authorizationContext.GetAuthorizationInfo(HttpContext).ConfigureAwait(false);
        if (authInfo is not null)
        {
            if (authInfo.User is not null)
            {
                return authInfo.User;
            }

            if (authInfo.UserId != Guid.Empty)
            {
                return _userManager.GetUserById(authInfo.UserId);
            }

            if (authInfo.IsApiKey && apiKeyUserId.HasValue && apiKeyUserId.Value != Guid.Empty)
            {
                return _userManager.GetUserById(apiKeyUserId.Value);
            }
        }

        var claimValue = HttpContext?.User?.FindFirstValue("Jellyfin-UserId")
            ?? HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? HttpContext?.User?.FindFirstValue("sub");

        if (Guid.TryParse(claimValue, out var claimUserId) && claimUserId != Guid.Empty)
        {
            return _userManager.GetUserById(claimUserId);
        }

        return null;
    }

    private ActionResult<T> MapResult<T>(MessageOperationResult<T> result)
    {
        return result.Status switch
        {
            MessageOperationStatus.Ok => Ok(result.Value),
            MessageOperationStatus.NotFound => NotFound(new { error = result.ErrorMessage }),
            MessageOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
            MessageOperationStatus.BadRequest => BadRequest(new { error = result.ErrorMessage }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    private ActionResult MapNoContentResult(MessageOperationResult<bool> result)
    {
        return result.Status switch
        {
            MessageOperationStatus.Ok => NoContent(),
            MessageOperationStatus.NotFound => NotFound(new { error = result.ErrorMessage }),
            MessageOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
            MessageOperationStatus.BadRequest => BadRequest(new { error = result.ErrorMessage }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
