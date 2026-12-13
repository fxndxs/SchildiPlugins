using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>Capabilities, recipients, and per-user privacy endpoints under <c>/SchildiConnect</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiConnect")]
[Produces("application/json")]
public sealed class ConnectInfoController : ControllerBase
{
    private readonly IMessageService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="ConnectInfoController"/>.</summary>
    public ConnectInfoController(IMessageService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets SchildiConnect plugin capabilities, server ID, and enabled module flags.</summary>
    [HttpGet("Info")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ConnectPluginInfoDto>> GetInfo()
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        return Ok(_service.GetPluginInfo(user));
    }

    /// <summary>Lists reachable users on this server (optionally filtered by item access).</summary>
    [HttpGet("Recipients")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ConnectUserDto>>> GetRecipients(
        [FromQuery] Guid? itemId = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return Ok(await _service.GetRecipientsAsync(user, itemId, ct).ConfigureAwait(false));
    }

    /// <summary>Gets the caller's effective SchildiConnect privacy preferences.</summary>
    [HttpGet("Preferences")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ConnectPreferencesDto>> GetPreferences(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return Ok(await _service.GetPreferencesAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Updates the caller's SchildiConnect privacy overrides.</summary>
    [HttpPut("Preferences")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ConnectPreferencesDto>> UpdatePreferences(
        [FromBody] UpdateConnectPreferencesRequest request,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var result = await _service.UpdatePreferencesAsync(user, request, ct).ConfigureAwait(false);
        return ControllerAuthHelper.ToActionResult(this, result);
    }
}
