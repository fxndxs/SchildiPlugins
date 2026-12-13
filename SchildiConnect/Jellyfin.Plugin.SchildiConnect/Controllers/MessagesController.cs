using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>Direct recommendation endpoints under <c>/SchildiConnect/Messages</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiConnect/Messages")]
[Produces("application/json")]
public sealed class MessagesController : ControllerBase
{
    private readonly IMessageService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="MessagesController"/>.</summary>
    public MessagesController(IMessageService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Sends direct recommendations to one or more users on this server.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<SendMessageResponseDto>> Send([FromBody] SendMessageRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var result = await _service.SendMessagesAsync(user, request, ct).ConfigureAwait(false);
        return ControllerAuthHelper.ToActionResult(this, result, StatusCodes.Status201Created);
    }

    /// <summary>Lists incoming recommendations for the authenticated user.</summary>
    [HttpGet("Inbox")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<MessageListResponseDto>> Inbox(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int startIndex = 0,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetInboxAsync(user, unreadOnly, startIndex, limit, ct).ConfigureAwait(false));
    }

    /// <summary>Lists sent recommendations for the authenticated user.</summary>
    [HttpGet("Sent")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<MessageListResponseDto>> Sent(
        [FromQuery] int startIndex = 0,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetSentAsync(user, startIndex, limit, ct).ConfigureAwait(false));
    }

    /// <summary>Marks a single inbox recommendation as read.</summary>
    [HttpPost("{messageId:guid}/Read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<DirectMessageDto>> MarkRead([FromRoute] Guid messageId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.MarkReadAsync(user, messageId, ct).ConfigureAwait(false));
    }

    /// <summary>Marks all unread inbox recommendations as read.</summary>
    [HttpPost("ReadAll")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> MarkAllRead(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var result = await _service.MarkAllReadAsync(user, ct).ConfigureAwait(false);
        return Ok(new { UpdatedCount = result.Value });
    }

    /// <summary>Records a quick reaction or short reply on an inbox recommendation.</summary>
    [HttpPost("{messageId:guid}/React")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<DirectMessageDto>> React(
        [FromRoute] Guid messageId,
        [FromBody] ReactToMessageRequest request,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.ReactToMessageAsync(user, messageId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Deletes or hides a recommendation.</summary>
    [HttpDelete("{messageId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete([FromRoute] Guid messageId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteMessageAsync(user, messageId, ct).ConfigureAwait(false));
    }
}
