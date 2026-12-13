using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>Movie-night voting &amp; match-finder endpoints under <c>/SchildiConnect/Vote</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiConnect/Vote")]
[Produces("application/json")]
public sealed class VoteController : ControllerBase
{
    private readonly IVoteService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="VoteController"/>.</summary>
    public VoteController(IVoteService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Creates a movie-night voting session.</summary>
    [HttpPost("Sessions")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<VoteSessionDto>> CreateSession([FromBody] CreateVoteSessionRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateSessionAsync(user, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Lists voting sessions visible to the caller.</summary>
    [HttpGet("Sessions")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VoteSessionDto>>> ListSessions(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetSessionsAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Gets (and joins if open) a voting session by code.</summary>
    [HttpGet("Sessions/{code}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<VoteSessionDto>> GetSession([FromRoute] string code, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetSessionAsync(user, code, ct).ConfigureAwait(false));
    }

    /// <summary>Casts a Yes/Maybe/No vote for a candidate inside a session.</summary>
    [HttpPost("Sessions/{code}/Vote")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<VoteSessionDto>> CastVote([FromRoute] string code, [FromBody] CastVoteRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CastVoteAsync(user, code, request, ct).ConfigureAwait(false));
    }

    /// <summary>Closes a voting session and declares the winning item.</summary>
    [HttpPost("Sessions/{code}/Close")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<VoteSessionDto>> CloseSession([FromRoute] string code, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CloseSessionAsync(user, code, ct).ConfigureAwait(false));
    }

    /// <summary>Records an asynchronous match-finder swipe.</summary>
    [HttpPost("Swipes")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Swipe([FromBody] SwipeRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.RecordSwipeAsync(user, request, ct).ConfigureAwait(false));
    }

    /// <summary>Finds titles that the caller and all given user IDs want to watch.</summary>
    [HttpGet("Matches")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<VoteMatchItemDto>>> Matches(
        [FromQuery] string? withUserIds = null,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();

        var parsed = (withUserIds ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty)
            .ToList();

        return ControllerAuthHelper.ToActionResult(this, await _service.GetMatchesAsync(user, parsed, ct).ConfigureAwait(false));
    }
}
