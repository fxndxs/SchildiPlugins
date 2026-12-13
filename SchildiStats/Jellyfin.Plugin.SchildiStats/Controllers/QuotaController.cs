using Jellyfin.Plugin.SchildiStats.Models;
using Jellyfin.Plugin.SchildiStats.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiStats.Controllers;

/// <summary>Optional daily time quota endpoints under <c>/SchildiStats</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiStats")]
[Produces("application/json")]
public sealed class QuotaController : ControllerBase
{
    private readonly IQuotaService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="QuotaController"/>.</summary>
    public QuotaController(IQuotaService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets today's quota status for the caller (or target user for admins).</summary>
    [HttpGet("Quota")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<QuotaStatusDto>> GetQuota([FromQuery] Guid? userId = null, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetQuotaAsync(user, userId, ct).ConfigureAwait(false));
    }

    /// <summary>Lists all configured user quotas (admin only).</summary>
    [HttpGet("Quotas")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<QuotaStatusDto>>> ListQuotas(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetAllQuotasAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Sets or clears a user's daily minute limit (admin only).</summary>
    [HttpPut("Quotas/{targetUserId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<QuotaStatusDto>> SetQuota([FromRoute] Guid targetUserId, [FromBody] SetUserQuotaRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.SetQuotaAsync(user, targetUserId, request.DailyLimitMinutes, ct).ConfigureAwait(false));
    }

    /// <summary>Grants same-day bonus minutes to a user (admin only).</summary>
    [HttpPost("Quotas/{targetUserId:guid}/Bonus")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<QuotaStatusDto>> GrantBonus([FromRoute] Guid targetUserId, [FromBody] GrantQuotaBonusRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GrantBonusAsync(user, targetUserId, request.BonusMinutes, ct).ConfigureAwait(false));
    }
}
