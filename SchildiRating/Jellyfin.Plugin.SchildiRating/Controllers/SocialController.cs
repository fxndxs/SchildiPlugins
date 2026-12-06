using System.Net.Mime;
using System.Security.Claims;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiRating.Models;
using Jellyfin.Plugin.SchildiRating.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiRating.Controllers;

/// <summary>
/// Public REST API for SchildiRating: shares native Jellyfin favorites and likes across server users
/// and provides per-item comments and user privacy preferences.
/// </summary>
[ApiController]
[Authorize]
[Route("SchildiRating")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class SocialController : ControllerBase
{
    private readonly ISocialService _socialService;
    private readonly IAuthorizationContext _authorizationContext;
    private readonly IUserManager _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SocialController"/> class.
    /// </summary>
    public SocialController(
        ISocialService socialService,
        IAuthorizationContext authorizationContext,
        IUserManager userManager)
    {
        _socialService = socialService;
        _authorizationContext = authorizationContext;
        _userManager = userManager;
    }

    /// <summary>
    /// Returns plugin version and enabled feature flags for client auto-discovery.
    /// </summary>
    /// <returns>Plugin capability metadata.</returns>
    [HttpGet("Info")]
    [ProducesResponseType(typeof(SocialPluginInfoDto), StatusCodes.Status200OK)]
    public ActionResult<SocialPluginInfoDto> GetInfo()
    {
        return Ok(_socialService.GetPluginInfo());
    }

    /// <summary>
    /// Returns shared native Jellyfin favorites, likes, dislikes, and comments for a single item.
    /// Clients should continue using Jellyfin's native endpoints (<c>POST/DELETE /UserFavoriteItems/{itemId}</c>
    /// and <c>POST/DELETE /UserItems/{itemId}/Rating</c>) to update favorites and likes.
    /// </summary>
    /// <param name="itemId">The Jellyfin item ID.</param>
    /// <param name="includeSelf">Whether to include the requesting user in the reaction lists (defaults to false).</param>
    /// <param name="sort">Comment sort order: <c>newest</c> (default) or <c>oldest</c>.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Social data for the item.</returns>
    [HttpGet("Items/{itemId:guid}")]
    [ProducesResponseType(typeof(ItemSocialResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ItemSocialResponseDto>> GetItemSocial(
        [FromRoute] Guid itemId,
        [FromQuery] bool includeSelf = false,
        [FromQuery] string sort = "newest",
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var newestFirst = !string.Equals(sort, "oldest", StringComparison.OrdinalIgnoreCase);
        var result = await _socialService
            .GetItemSocialAsync(currentUser, itemId, includeSelf, newestFirst, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Returns shared social summaries for multiple items in a single batched query using Jellyfin's native batch user-data API.
    /// </summary>
    /// <param name="request">Batch request containing item IDs and options.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Social summaries for visible requested items.</returns>
    [HttpPost("Items/Batch")]
    [ProducesResponseType(typeof(BatchSocialResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<BatchSocialResponseDto>> GetItemsBatch(
        [FromBody] BatchSocialRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _socialService
            .GetItemsBatchAsync(currentUser, request, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Returns popular items across server users based on native Jellyfin favorites, likes, and streamed watch hours
    /// (rolled up from episodes for series), filtered to items visible to the requesting user.
    /// </summary>
    /// <param name="limit">Maximum number of items to return (1–100, default 20).</param>
    /// <param name="includeItemTypes">Optional Jellyfin item types filter, comma-separated or repeated (e.g. <c>Movie,Series</c>).</param>
    /// <param name="includeSelf">Whether to include the requesting user's own favorites and likes (defaults to false).</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ranked list of popular items.</returns>
    [HttpGet("Items/Popular")]
    [ProducesResponseType(typeof(IReadOnlyList<PopularItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<PopularItemDto>>> GetPopularItems(
        [FromQuery] int limit = 20,
        [FromQuery] string[]? includeItemTypes = null,
        [FromQuery] bool includeSelf = false,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        if (!TryParseItemKinds(includeItemTypes, out var parsedTypes, out var parseError))
        {
            return BadRequest(new { error = parseError });
        }

        var popular = await _socialService
            .GetPopularItemsAsync(currentUser, limit, parsedTypes, includeSelf, cancellationToken)
            .ConfigureAwait(false);

        return Ok(popular);
    }

    /// <summary>
    /// Returns all comments on a visible Jellyfin item.
    /// </summary>
    /// <param name="itemId">The Jellyfin item ID.</param>
    /// <param name="sort">Sort order: <c>newest</c> (default) or <c>oldest</c>.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of comments for the item.</returns>
    [HttpGet("Items/{itemId:guid}/Comments")]
    [ProducesResponseType(typeof(IReadOnlyList<ItemCommentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ItemCommentDto>>> GetItemComments(
        [FromRoute] Guid itemId,
        [FromQuery] string sort = "newest",
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var newestFirst = !string.Equals(sort, "oldest", StringComparison.OrdinalIgnoreCase);
        var result = await _socialService
            .GetItemCommentsAsync(currentUser, itemId, newestFirst, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Adds a new comment to a visible Jellyfin item.
    /// </summary>
    /// <param name="itemId">The Jellyfin item ID.</param>
    /// <param name="request">Comment text and optional spoiler flag.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created comment.</returns>
    [HttpPost("Items/{itemId:guid}/Comments")]
    [ProducesResponseType(typeof(ItemCommentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ItemCommentDto>> CreateComment(
        [FromRoute] Guid itemId,
        [FromBody] CreateCommentRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _socialService
            .CreateCommentAsync(currentUser, itemId, request, cancellationToken)
            .ConfigureAwait(false);

        if (result.Status == SocialOperationStatus.Ok && result.Value is not null)
        {
            return StatusCode(StatusCodes.Status201Created, result.Value);
        }

        return MapResult(result);
    }

    /// <summary>
    /// Updates an existing comment authored by the requesting user.
    /// </summary>
    /// <param name="commentId">The comment ID.</param>
    /// <param name="request">Updated text and spoiler flag.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated comment.</returns>
    [HttpPut("Comments/{commentId:guid}")]
    [ProducesResponseType(typeof(ItemCommentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ItemCommentDto>> UpdateComment(
        [FromRoute] Guid commentId,
        [FromBody] UpdateCommentRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _socialService
            .UpdateCommentAsync(currentUser, commentId, request, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Deletes a comment authored by the requesting user, or any comment when called by a Jellyfin administrator.
    /// </summary>
    /// <param name="commentId">The comment ID.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>No content on success.</returns>
    [HttpDelete("Comments/{commentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteComment(
        [FromRoute] Guid commentId,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _socialService
            .DeleteCommentAsync(currentUser, commentId, cancellationToken)
            .ConfigureAwait(false);

        return result.Status switch
        {
            SocialOperationStatus.Ok => NoContent(),
            SocialOperationStatus.NotFound => NotFound(new { error = result.ErrorMessage }),
            SocialOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
            SocialOperationStatus.BadRequest => BadRequest(new { error = result.ErrorMessage }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Returns the most recent comments across the server, filtered to items visible to the requesting user.
    /// </summary>
    /// <param name="limit">Maximum number of comments to return (1–100, default 20).</param>
    /// <param name="includeItemTypes">Optional Jellyfin item types filter, comma-separated or repeated (e.g. <c>Movie,Series</c>).</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Recent comments with lightweight item metadata.</returns>
    [HttpGet("Comments/Recent")]
    [ProducesResponseType(typeof(IReadOnlyList<RecentCommentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<RecentCommentDto>>> GetRecentComments(
        [FromQuery] int limit = 20,
        [FromQuery] string[]? includeItemTypes = null,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        if (!TryParseItemKinds(includeItemTypes, out var parsedTypes, out var parseError))
        {
            return BadRequest(new { error = parseError });
        }

        var recent = await _socialService
            .GetRecentCommentsAsync(currentUser, limit, parsedTypes, cancellationToken)
            .ConfigureAwait(false);

        return Ok(recent);
    }

    /// <summary>
    /// Returns the requesting user's effective sharing privacy preferences.
    /// </summary>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>User sharing preferences.</returns>
    [HttpGet("Preferences")]
    [ProducesResponseType(typeof(UserSocialPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserSocialPreferencesDto>> GetPreferences(
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var prefs = await _socialService
            .GetUserPreferencesAsync(currentUser, cancellationToken)
            .ConfigureAwait(false);

        return Ok(prefs);
    }

    /// <summary>
    /// Updates the requesting user's sharing privacy preferences (if allowed by the server administrator).
    /// </summary>
    /// <param name="request">Updated sharing preferences. Pass null for any field to reset it to the server default.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated effective sharing preferences.</returns>
    [HttpPut("Preferences")]
    [ProducesResponseType(typeof(UserSocialPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<UserSocialPreferencesDto>> UpdatePreferences(
        [FromBody] UpdateUserSocialPreferencesRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _socialService
            .UpdateUserPreferencesAsync(currentUser, request, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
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

    private static bool TryParseItemKinds(
        string[]? rawValues,
        out IReadOnlyList<BaseItemKind>? parsed,
        out string? errorMessage)
    {
        parsed = null;
        errorMessage = null;

        if (rawValues is null || rawValues.Length == 0)
        {
            return true;
        }

        var kinds = new List<BaseItemKind>();
        foreach (var entry in rawValues)
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                continue;
            }

            foreach (var token in entry.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!Enum.TryParse<BaseItemKind>(token, ignoreCase: true, out var kind))
                {
                    errorMessage = $"Unknown item type '{token}'.";
                    return false;
                }

                if (!kinds.Contains(kind))
                {
                    kinds.Add(kind);
                }
            }
        }

        parsed = kinds.Count > 0 ? kinds : null;
        return true;
    }

    private ActionResult<T> MapResult<T>(SocialOperationResult<T> result)
    {
        return result.Status switch
        {
            SocialOperationStatus.Ok => Ok(result.Value),
            SocialOperationStatus.NotFound => NotFound(new { error = result.ErrorMessage }),
            SocialOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
            SocialOperationStatus.BadRequest => BadRequest(new { error = result.ErrorMessage }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
