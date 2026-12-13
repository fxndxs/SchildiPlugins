using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiLibrary.Controllers;

/// <summary>Capabilities endpoint under <c>/SchildiLibrary/Info</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiLibrary")]
[Produces("application/json")]
public sealed class LibraryInfoController : ControllerBase
{
    private readonly IWatchlistService _service;

    /// <summary>Initializes a new instance of <see cref="LibraryInfoController"/>.</summary>
    public LibraryInfoController(IWatchlistService service)
    {
        _service = service;
    }

    /// <summary>Gets SchildiLibrary capabilities and limits.</summary>
    [HttpGet("Info")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<LibraryPluginInfoDto> Info() => Ok(_service.GetPluginInfo());
}
