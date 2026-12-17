using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiStats.Controllers;

/// <summary>Capabilities and privacy endpoints under <c>/SchildiStats</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiStats")]
[Produces("application/json")]
public sealed class StatsInfoController : ControllerBase
{
    private readonly IStatsReportService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;
    private readonly PlaybackReportingImporter _importer;
    private readonly JellyfinPlayedImporter _playedImporter;

    /// <summary>Initializes a new instance of <see cref="StatsInfoController"/>.</summary>
    public StatsInfoController(IStatsReportService service, IAuthorizationContext auth, IUserManager users, PlaybackReportingImporter importer, JellyfinPlayedImporter playedImporter)
    {
        _service = service;
        _auth = auth;
        _users = users;
        _importer = importer;
        _playedImporter = playedImporter;
    }

    /// <summary>Admin: takes over watch history from the official Playback Reporting plugin (safe to run again).</summary>
    [HttpPost("Import/PlaybackReporting")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PlaybackReportingImportResultDto>> ImportPlaybackReporting(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        if (!StatsCategoryHelper.IsAdmin(user)) return StatusCode(StatusCodes.Status403Forbidden);
        return Ok(await _importer.ImportAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Admin: estimates older history from Jellyfin's own watched status (once per user).</summary>
    [HttpPost("Import/JellyfinPlayed")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PlaybackReportingImportResultDto>> ImportJellyfinPlayed(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        if (!StatsCategoryHelper.IsAdmin(user)) return StatusCode(StatusCodes.Status403Forbidden);
        return Ok(await _playedImporter.ImportAsync(ct).ConfigureAwait(false));
    }

    /// <summary>Gets SchildiStats capabilities and module flags.</summary>
    [HttpGet("Info")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<StatsPluginInfoDto>> Info()
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        return Ok(_service.GetPluginInfo(user));
    }

    /// <summary>Gets caller's effective privacy preferences.</summary>
    [HttpGet("Preferences")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<StatsPreferencesDto>> GetPreferences(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return Ok(await _service.GetPreferencesAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Updates caller's privacy overrides.</summary>
    [HttpPut("Preferences")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<StatsPreferencesDto>> UpdatePreferences([FromBody] UpdateStatsPreferencesRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UpdatePreferencesAsync(user, request, ct).ConfigureAwait(false));
    }
}
