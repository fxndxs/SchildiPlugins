using Jellyfin.Plugin.SchildiConnect.Models;
using Jellyfin.Plugin.SchildiConnect.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>Playback issue reporting, lightweight media requests, and server announcements under <c>/SchildiConnect/Desk</c>.</summary>
[ApiController]
[Authorize]
[Route("SchildiConnect/Desk")]
[Produces("application/json")]
public sealed class DeskController : ControllerBase
{
    private readonly IDeskService _service;
    private readonly IAuthorizationContext _auth;
    private readonly IUserManager _users;

    /// <summary>Initializes a new instance of <see cref="DeskController"/>.</summary>
    public DeskController(IDeskService service, IAuthorizationContext auth, IUserManager users)
    {
        _service = service;
        _auth = auth;
        _users = users;
    }

    /// <summary>Reports a playback or file issue on a media item.</summary>
    [HttpPost("Issues")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<IssueReportDto>> CreateIssue([FromBody] CreateIssueReportRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateIssueAsync(user, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Lists issue reports (all for admins, own tickets for standard users).</summary>
    [HttpGet("Issues")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<IssueReportDto>>> ListIssues(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetIssuesAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Updates an issue ticket status and reply note (admin only).</summary>
    [HttpPut("Issues/{issueId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IssueReportDto>> UpdateIssue([FromRoute] Guid issueId, [FromBody] UpdateIssueReportRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UpdateIssueAsync(user, issueId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Creates a lightweight media request.</summary>
    [HttpPost("Requests")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<MediaRequestDto>> CreateRequest([FromBody] CreateMediaRequestRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateMediaRequestAsync(user, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Lists media requests (all for admins, own for standard users).</summary>
    [HttpGet("Requests")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MediaRequestDto>>> ListRequests(CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetMediaRequestsAsync(user, ct).ConfigureAwait(false));
    }

    /// <summary>Updates a media request (admin only).</summary>
    [HttpPut("Requests/{requestId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<MediaRequestDto>> UpdateRequest([FromRoute] Guid requestId, [FromBody] UpdateMediaRequestRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.UpdateMediaRequestAsync(user, requestId, request, ct).ConfigureAwait(false));
    }

    /// <summary>Withdraws a media request (own for standard users, any for admins).</summary>
    [HttpDelete("Requests/{requestId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteRequest([FromRoute] Guid requestId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteMediaRequestAsync(user, requestId, ct).ConfigureAwait(false));
    }

    /// <summary>Lists active server announcements.</summary>
    [HttpGet("Announcements")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ServerAnnouncementDto>>> ListAnnouncements(
        [FromQuery] bool includeDismissed = false,
        CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.GetAnnouncementsAsync(user, includeDismissed, ct).ConfigureAwait(false));
    }

    /// <summary>Creates a server announcement (admin only).</summary>
    [HttpPost("Announcements")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    public async Task<ActionResult<ServerAnnouncementDto>> CreateAnnouncement([FromBody] CreateAnnouncementRequest request, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToActionResult(this, await _service.CreateAnnouncementAsync(user, request, ct).ConfigureAwait(false), StatusCodes.Status201Created);
    }

    /// <summary>Dismisses an announcement for the calling user.</summary>
    [HttpPost("Announcements/{announcementId:guid}/Dismiss")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DismissAnnouncement([FromRoute] Guid announcementId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DismissAnnouncementAsync(user, announcementId, ct).ConfigureAwait(false));
    }

    /// <summary>Deletes a server announcement (admin only).</summary>
    [HttpDelete("Announcements/{announcementId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteAnnouncement([FromRoute] Guid announcementId, CancellationToken ct = default)
    {
        var user = await ControllerAuthHelper.ResolveCurrentUserAsync(Request, _auth, _users).ConfigureAwait(false);
        if (user is null) return Unauthorized();
        return ControllerAuthHelper.ToNoContentResult(this, await _service.DeleteAnnouncementAsync(user, announcementId, ct).ConfigureAwait(false));
    }
}
