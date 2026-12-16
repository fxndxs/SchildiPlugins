using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiStats.Controllers;

/// <summary>Screen time, top items, playback history, and reading session endpoints under <c>/SchildiStats</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiStats")]
[Produces("application/json")]
public sealed class StatsReportController : ControllerBase
{
    private readonly IStatsReportService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="StatsReportController"/>.</summary>
    public StatsReportController(IStatsReportService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets daily screen-time and reading-time breakdown.</summary>
    [HttpGet("Report")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<StatsReportDto>> Report(
        [FromQuery] int days = 30,
        [FromQuery] Guid? userId = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetReportAsync(user, userId, days, ct).ConfigureAwait(false));
    }

    /// <summary>Gets top watched/read titles in the requested span.</summary>
    [HttpGet("TopItems")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TopItemDto>>> TopItems(
        [FromQuery] int days = 30,
        [FromQuery] int limit = 20,
        [FromQuery] Guid? userId = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetTopItemsAsync(user, userId, days, limit, ct).ConfigureAwait(false));
    }

    /// <summary>Gets the most watched movies and series across all users ("trending now"), ranked by playback time.</summary>
    [HttpGet("Trending")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TopItemDto>>> Trending(
        [FromQuery] int days = 30,
        [FromQuery] int limit = 20,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return Ok(await _service.GetTrendingAsync(user, days, limit, ct).ConfigureAwait(false));
    }

    /// <summary>Gets recent detailed sessions.</summary>
    [HttpGet("History")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<StatsHistoryEntryDto>>> History(
        [FromQuery] int days = 30,
        [FromQuery] int limit = 50,
        [FromQuery] Guid? userId = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetHistoryAsync(user, userId, days, limit, ct).ConfigureAwait(false));
    }

    /// <summary>Records an e-book reading session from SchildiBooks.</summary>
    [HttpPost("ReadingSession")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<StatsHistoryEntryDto>> RecordReading([FromBody] ReadingSessionRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.RecordReadingSessionAsync(user, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }
}
