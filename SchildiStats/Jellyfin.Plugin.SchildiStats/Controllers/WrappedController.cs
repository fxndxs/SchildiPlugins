using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiStats.Controllers;

/// <summary>Wrapped yearly/monthly recaps and opt-in leaderboard endpoints under <c>/SchildiStats</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiStats")]
[Produces("application/json")]
public sealed class WrappedController : ControllerBase
{
    private readonly IWrappedService _service;
    private readonly IServerYearService _serverYear;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="WrappedController"/>.</summary>
    public WrappedController(IWrappedService service, IServerYearService serverYear, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _serverYear = serverYear;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets a yearly or monthly Schildi Wrapped summary.</summary>
    [HttpGet("Wrapped")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<WrappedReportDto>> Wrapped(
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        [FromQuery] Guid? userId = null,
        [FromQuery] string? media = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetWrappedAsync(user, userId, year, month, media, ct).ConfigureAwait(false));
    }

    /// <summary>Gets the caller's buddy for a year: the opted-in user with the most similar titles; 404 if there is none.</summary>
    [HttpGet("Buddy")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BuddyDto>> Buddy(
        [FromQuery] int? year = null,
        [FromQuery] string? media = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetBuddyAsync(user, year, media, ct).ConfigureAwait(false));
    }

    /// <summary>Gets the anonymous server-wide yearly recap across opted-in users; 404 with fewer than two participants.</summary>
    [HttpGet("ServerYear")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ServerYearDto>> ServerYear(
        [FromQuery] int? year = null,
        [FromQuery] string? media = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _serverYear.GetServerYearAsync(user, year, media, ct).ConfigureAwait(false));
    }

    /// <summary>Gets the opt-in server leaderboard.</summary>
    [HttpGet("Leaderboard")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LeaderboardEntryDto>>> Leaderboard(
        [FromQuery] int days = 30,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetLeaderboardAsync(user, days, ct).ConfigureAwait(false));
    }
}
