using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiSocial.Controllers;

/// <summary>Capabilities and privacy endpoints under <c>/SchildiSocial</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiSocial")]
[Produces("application/json")]
public sealed class SocialInfoController : ControllerBase
{
    private readonly ISocialPreferencesService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="SocialInfoController"/>.</summary>
    public SocialInfoController(ISocialPreferencesService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets SchildiSocial capabilities and defaults.</summary>
    [HttpGet("Info")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<SocialPluginInfoDto> Info() => Ok(_service.GetPluginInfo());

    /// <summary>Gets caller's effective sharing preferences.</summary>
    [HttpGet("Preferences")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<SocialPreferencesDto>> GetPreferences(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return Ok(await _service.GetPreferencesAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Updates caller's sharing overrides.</summary>
    [HttpPut("Preferences")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<SocialPreferencesDto>> UpdatePreferences([FromBody] UpdateSocialPreferencesRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UpdatePreferencesAsync(user, request, ct).ConfigureAwait(false));
    }
}
