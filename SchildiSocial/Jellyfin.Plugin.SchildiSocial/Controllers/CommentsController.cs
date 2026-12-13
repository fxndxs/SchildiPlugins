using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiSocial.Controllers;

/// <summary>Item comment CRUD and recent comment feed endpoints under <c>/SchildiSocial</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiSocial")]
[Produces("application/json")]
public sealed class CommentsController : ControllerBase
{
    private readonly ICommentService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="CommentsController"/>.</summary>
    public CommentsController(ICommentService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Lists recent comments across visible items.</summary>
    [HttpGet("Comments/Recent")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RecentCommentDto>>> Recent(
        [FromQuery] int limit = 20,
        [FromQuery] string? includeItemTypes = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var kinds = string.IsNullOrWhiteSpace(includeItemTypes)
            ? null
            : includeItemTypes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Enum.TryParse<BaseItemKind>(s, true, out var k) ? (BaseItemKind?)k : null)
                .Where(k => k.HasValue).Select(k => k!.Value).ToList();
        return Ok(await _service.GetRecentCommentsAsync(user, limit, kinds, ct).ConfigureAwait(false));
    }

    /// <summary>Creates a new comment on an item.</summary>
    [HttpPost("Items/{itemId:guid}/Comments")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<ItemCommentDto>> Create([FromRoute] Guid itemId, [FromBody] SaveCommentRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateCommentAsync(user, itemId, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Updates an own comment.</summary>
    [HttpPut("Comments/{commentId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ItemCommentDto>> Update([FromRoute] Guid commentId, [FromBody] SaveCommentRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UpdateCommentAsync(user, commentId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Deletes an own comment (or any comment as admin).</summary>
    [HttpDelete("Comments/{commentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete([FromRoute] Guid commentId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteCommentAsync(user, commentId, ct).ConfigureAwait(false));
    }
}
