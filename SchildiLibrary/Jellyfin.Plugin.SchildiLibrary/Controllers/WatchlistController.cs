using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiLibrary.Controllers;

/// <summary>Dedicated per-user watchlist endpoints under <c>/SchildiLibrary/Watchlist</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiLibrary/Watchlist")]
[Produces("application/json")]
public sealed class WatchlistController : ControllerBase
{
    private readonly IWatchlistService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="WatchlistController"/>.</summary>
    public WatchlistController(IWatchlistService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Lists items on the caller's watchlist.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<WatchlistResponseDto>> Get(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetWatchlistAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Adds an item to the caller's watchlist.</summary>
    [HttpPost("{itemId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<WatchlistItemDto>> Add([FromRoute] Guid itemId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.AddAsync(user, itemId, ct).ConfigureAwait(false));
    }

    /// <summary>Removes an item from the caller's watchlist.</summary>
    [HttpDelete("{itemId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove([FromRoute] Guid itemId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.RemoveAsync(user, itemId, ct).ConfigureAwait(false));
    }
}
