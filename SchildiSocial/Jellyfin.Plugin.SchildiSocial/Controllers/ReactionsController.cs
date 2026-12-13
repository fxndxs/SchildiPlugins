using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiSocial.Controllers;

/// <summary>Shared favorites, likes, batch queries, and popularity endpoints under <c>/SchildiSocial/Items</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiSocial/Items")]
[Produces("application/json")]
public sealed class ReactionsController : ControllerBase
{
    private readonly IReactionService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="ReactionsController"/>.</summary>
    public ReactionsController(IReactionService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets shared reactions and comments for a single item.</summary>
    [HttpGet("{itemId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ItemSocialResponseDto>> GetItem(
        [FromRoute] Guid itemId,
        [FromQuery] bool includeSelf = false,
        [FromQuery] string sort = "newest",
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var newest = !string.Equals(sort, "oldest", StringComparison.OrdinalIgnoreCase);
        return ControllerAuthHelper.ToActionResult(this, await _service.GetItemSocialAsync(user, itemId, includeSelf, newest, ct).ConfigureAwait(false));
    }

    /// <summary>Batch-queries reactions and counts for multiple items.</summary>
    [HttpPost("Batch")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<BatchSocialResponseDto>> Batch([FromBody] BatchSocialRequestDto request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetItemsBatchAsync(user, request, ct).ConfigureAwait(false));
    }

    /// <summary>Lists popular titles across server users.</summary>
    [HttpGet("Popular")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PopularItemDto>>> Popular(
        [FromQuery] int limit = 20,
        [FromQuery] string? includeItemTypes = null,
        [FromQuery] bool includeSelf = false,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var kinds = ParseKinds(includeItemTypes);
        return Ok(await _service.GetPopularAsync(user, limit, kinds, includeSelf, ct).ConfigureAwait(false));
    }

    private static IReadOnlyList<BaseItemKind>? ParseKinds(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var list = raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Enum.TryParse<BaseItemKind>(s, true, out var k) ? (BaseItemKind?)k : null)
            .Where(k => k.HasValue)
            .Select(k => k!.Value)
            .ToList();
        return list.Count > 0 ? list : null;
    }
}
