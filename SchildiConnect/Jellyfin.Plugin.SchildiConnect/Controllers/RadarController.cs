using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>Release radar subscription and bundled feed endpoints under <c>/SchildiConnect/Radar</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiConnect/Radar")]
[Produces("application/json")]
public sealed class RadarController : ControllerBase
{
    private readonly IRadarService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="RadarController"/>.</summary>
    public RadarController(IRadarService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Lists the caller's release radar subscriptions.</summary>
    [HttpGet("Subscriptions")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RadarSubscriptionDto>>> GetSubscriptions(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetSubscriptionsAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Adds a new release radar subscription.</summary>
    [HttpPost("Subscriptions")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<RadarSubscriptionDto>> CreateSubscription([FromBody] CreateRadarSubscriptionRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateSubscriptionAsync(user, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Removes a release radar subscription.</summary>
    [HttpDelete("Subscriptions/{subscriptionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteSubscription([FromRoute] Guid subscriptionId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteSubscriptionAsync(user, subscriptionId, ct).ConfigureAwait(false));
    }

    /// <summary>Gets the caller's bundled release radar feed.</summary>
    [HttpGet("Feed")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<RadarFeedResponseDto>> GetFeed(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetFeedAsync(user, unreadOnly, limit, ct).ConfigureAwait(false));
    }

    /// <summary>Marks all unread release radar items as read.</summary>
    [HttpPost("Feed/ReadAll")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<object>> MarkAllRead(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var result = await _service.MarkAllReadAsync(user, ct).ConfigureAwait(false);
        return Ok(new { UpdatedCount = result.Value });
    }
}
