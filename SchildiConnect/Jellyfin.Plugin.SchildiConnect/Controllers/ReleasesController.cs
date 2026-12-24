using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>Authenticated endpoints for locked titles under <c>/SchildiConnect/Releases</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiConnect/Releases")]
[Produces("application/json")]
public sealed class ReleasesController : ControllerBase
{
    private readonly ReleaseService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="ReleasesController"/>.</summary>
    public ReleasesController(ReleaseService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Lists all locked titles with their codes (administrators and release managers).</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ReleaseDto>>> List(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetLockedAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Locks a movie, series, season, or episode, or several of them under one code, and returns it (administrators and release managers).</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReleaseDto>> Lock([FromBody] LockReleaseRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.LockAsync(user, request.ItemIds ?? [request.ItemId], ct).ConfigureAwait(false));
    }

    /// <summary>Turns "lock new titles" on or off (administrators and release managers).</summary>
    [HttpPut("LockNewItems")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SetLockNewItems([FromBody] LockNewItemsRequest request)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, _service.SetLockNewItems(user, request.Enabled));
    }

    /// <summary>Unlocks the titles behind a code for everybody and names them, so the app can celebrate and open them.</summary>
    [HttpPost("{code}/Unlock")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ReleaseUnlockDto>> Unlock([FromRoute] string code, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UnlockAsync(code, user, ct).ConfigureAwait(false));
    }
}
