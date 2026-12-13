using Jellyfin.Plugin.SchildiSocial.Models;
using Jellyfin.Plugin.SchildiSocial.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiSocial.Controllers;

/// <summary>Scene moments, Kaleidescape demos, post-credits alerts, chapter overlays, and book-club quotes under <c>/SchildiSocial</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiSocial")]
[Produces("application/json")]
public sealed class MomentsController : ControllerBase
{
    private readonly IMomentService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="MomentsController"/>.</summary>
    public MomentsController(IMomentService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets moments, post-credits metadata, and custom chapter labels for an item.</summary>
    [HttpGet("Items/{itemId:guid}/Moments")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ItemMomentsResponseDto>> GetItemMoments([FromRoute] Guid itemId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetItemMomentsAsync(user, itemId, ct).ConfigureAwait(false));
    }

    /// <summary>Creates a scene moment on an item.</summary>
    [HttpPost("Items/{itemId:guid}/Moments")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<SceneMomentDto>> CreateMoment([FromRoute] Guid itemId, [FromBody] SaveMomentRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateMomentAsync(user, itemId, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Updates an own scene moment.</summary>
    [HttpPut("Moments/{momentId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<SceneMomentDto>> UpdateMoment([FromRoute] Guid momentId, [FromBody] SaveMomentRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UpdateMomentAsync(user, momentId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Deletes a scene moment.</summary>
    [HttpDelete("Moments/{momentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteMoment([FromRoute] Guid momentId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteMomentAsync(user, momentId, ct).ConfigureAwait(false));
    }

    /// <summary>Replaces custom chapter labels for an item (admin only).</summary>
    [HttpPut("Items/{itemId:guid}/Chapters")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ChapterLabelDto>>> SetChapters([FromRoute] Guid itemId, [FromBody] SetChapterLabelsRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.SetChapterLabelsAsync(user, itemId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Returns all accessible HomeTheaterDemo scenes across the server.</summary>
    [HttpGet("Moments/DemoReel")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SceneMomentDto>>> DemoReel(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return Ok(await _service.GetDemoReelAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Gets shared book-club quotes for a book item.</summary>
    [HttpGet("Items/{itemId:guid}/Quotes")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BookQuoteDto>>> GetQuotes([FromRoute] Guid itemId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetBookQuotesAsync(user, itemId, ct).ConfigureAwait(false));
    }

    /// <summary>Shares a book-club quote for a book item.</summary>
    [HttpPost("Items/{itemId:guid}/Quotes")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<BookQuoteDto>> CreateQuote([FromRoute] Guid itemId, [FromBody] CreateBookQuoteRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateBookQuoteAsync(user, itemId, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Deletes a book-club quote.</summary>
    [HttpDelete("Quotes/{quoteId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteQuote([FromRoute] Guid quoteId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteBookQuoteAsync(user, quoteId, ct).ConfigureAwait(false));
    }
}
