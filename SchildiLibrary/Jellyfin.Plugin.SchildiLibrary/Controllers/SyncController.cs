using Jellyfin.Plugin.SchildiLibrary.Models;
using Jellyfin.Plugin.SchildiLibrary.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiLibrary.Controllers;

/// <summary>SchildiBooks highlights sync/export and cross-device profile sync endpoints under <c>/SchildiLibrary/Sync</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiLibrary/Sync")]
[Produces("application/json")]
public sealed class SyncController : ControllerBase
{
    private readonly ISyncService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="SyncController"/>.</summary>
    public SyncController(ISyncService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Gets all highlight records (including tombstones) for a book.</summary>
    [HttpGet("Books/{itemId:guid}/Highlights")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<MergeBookHighlightsResponseDto>> GetHighlights([FromRoute] Guid itemId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetBookHighlightsAsync(user, itemId, ct).ConfigureAwait(false));
    }

    /// <summary>Reconciles client book highlights with the server using tombstone CRDT merge.</summary>
    [HttpPost("Books/{itemId:guid}/Highlights/Merge")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<MergeBookHighlightsResponseDto>> MergeHighlights(
        [FromRoute] Guid itemId,
        [FromBody] MergeBookHighlightsRequest request,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.MergeBookHighlightsAsync(user, itemId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Exports non-deleted highlights and notes of a book as Markdown.</summary>
    [HttpGet("Books/{itemId:guid}/Highlights/Export")]
    [Produces("text/markdown")]
    public async Task<IActionResult> ExportMarkdown([FromRoute] Guid itemId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        var res = await _service.ExportBookHighlightsMarkdownAsync(user, itemId, ct).ConfigureAwait(false);
        if (res.Status != LibraryOperationStatus.Ok)
        {
            return res.Status == LibraryOperationStatus.NotFound ? NotFound(new { Error = res.Error }) : StatusCode(StatusCodes.Status403Forbidden, new { Error = res.Error });
        }

        return Content(res.Value ?? string.Empty, "text/markdown; charset=utf-8");
    }

    /// <summary>Gets a saved per-user sync namespace (e.g. trackMemory, homeLayout, musicPresets).</summary>
    [HttpGet("Namespaces/{ns}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProfileNamespaceDto>> GetNamespace([FromRoute] string ns, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetNamespaceAsync(user, ns, ct).ConfigureAwait(false));
    }

    /// <summary>Saves a per-user sync namespace JSON payload.</summary>
    [HttpPut("Namespaces/{ns}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<ProfileNamespaceDto>> SaveNamespace(
        [FromRoute] string ns,
        [FromBody] UpdateProfileNamespaceRequest request,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.SaveNamespaceAsync(user, ns, request, ct).ConfigureAwait(false));
    }
}
