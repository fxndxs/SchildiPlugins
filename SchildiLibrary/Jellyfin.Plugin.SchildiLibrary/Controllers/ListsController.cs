using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiLibrary.Controllers;

/// <summary>Timelines, custom/collaborative lists, and smart lists endpoints under <c>/SchildiLibrary/Lists</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiLibrary/Lists")]
[Produces("application/json")]
public sealed class ListsController : ControllerBase
{
    private readonly ICustomListService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="ListsController"/>.</summary>
    public ListsController(ICustomListService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Lists all lists visible to the caller (own + shared/collaborative).</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CustomListDto>>> GetAll([FromQuery] string? kind = null, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetListsAsync(user, kind, ct).ConfigureAwait(false));
    }

    /// <summary>Creates a new Timeline, Custom, or Smart list.</summary>
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<CustomListDto>> Create([FromBody] SaveListRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateListAsync(user, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Updates list settings, entries, or smart filter.</summary>
    [HttpPut("{listId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<CustomListDto>> Update([FromRoute] Guid listId, [FromBody] SaveListRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UpdateListAsync(user, listId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Deletes a list.</summary>
    [HttpDelete("{listId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete([FromRoute] Guid listId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteListAsync(user, listId, ct).ConfigureAwait(false));
    }

    /// <summary>Resolves all entries (or executes smart rules) with live availability and watched progress.</summary>
    [HttpGet("{listId:guid}/Resolve")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ResolvedListDto>> Resolve([FromRoute] Guid listId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.ResolveListAsync(user, listId, ct).ConfigureAwait(false));
    }

    /// <summary>Appends an entry to a Timeline or Custom/Collaborative list.</summary>
    [HttpPost("{listId:guid}/Items")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<CustomListDto>> AddItem([FromRoute] Guid listId, [FromBody] AddListEntryRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.AddEntryAsync(user, listId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Reorders entries inside a list.</summary>
    [HttpPut("{listId:guid}/Reorder")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<CustomListDto>> Reorder([FromRoute] Guid listId, [FromBody] ReorderListEntriesRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.ReorderEntriesAsync(user, listId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Removes an entry from a list.</summary>
    [HttpDelete("{listId:guid}/Items/{entryId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<CustomListDto>> RemoveItem([FromRoute] Guid listId, [FromRoute] Guid entryId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.RemoveEntryAsync(user, listId, entryId, ct).ConfigureAwait(false));
    }
}
