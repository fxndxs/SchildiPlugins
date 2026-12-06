using System.Globalization;
using System.Net.Mime;
using System.Security.Claims;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiWatchtime.Models;
using Jellyfin.Plugin.SchildiWatchtime.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiWatchtime.Controllers;

/// <summary>
/// Public REST API for SchildiWatchtime: exposes per-user screen time reports, top watched items,
/// playback history, and user privacy preferences under <c>/SchildiWatchtime/...</c>.
/// </summary>
[ApiController]
[Authorize]
[Route("SchildiWatchtime")]
[Produces(MediaTypeNames.Application.Json)]
public sealed class WatchtimeController : ControllerBase
{
    private readonly IWatchtimeService _watchtimeService;
    private readonly IAuthorizationContext _authorizationContext;
    private readonly IUserManager _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="WatchtimeController"/> class.
    /// </summary>
    public WatchtimeController(
        IWatchtimeService watchtimeService,
        IAuthorizationContext authorizationContext,
        IUserManager userManager)
    {
        _watchtimeService = watchtimeService;
        _authorizationContext = authorizationContext;
        _userManager = userManager;
    }

    /// <summary>
    /// Returns plugin version and active feature flags for client auto-discovery.
    /// </summary>
    /// <returns>Plugin capability metadata.</returns>
    [HttpGet("Info")]
    [ProducesResponseType(typeof(WatchtimePluginInfoDto), StatusCodes.Status200OK)]
    public ActionResult<WatchtimePluginInfoDto> GetInfo()
    {
        return Ok(_watchtimeService.GetPluginInfo());
    }

    /// <summary>
    /// Returns a gapless daily screen time report with media category breakdown for the requesting user
    /// (or any target user when called by a Jellyfin administrator).
    /// </summary>
    /// <param name="days">Number of trailing calendar days to include (default 30).</param>
    /// <param name="from">Optional inclusive start date (<c>yyyy-MM-dd</c>).</param>
    /// <param name="to">Optional inclusive end date (<c>yyyy-MM-dd</c>).</param>
    /// <param name="includeItemTypes">Optional Jellyfin item types filter, comma-separated or repeated (e.g. <c>Movie,Episode</c>).</param>
    /// <param name="timeZone">Optional IANA or system time zone ID (default <c>UTC</c>).</param>
    /// <param name="utcOffsetMinutes">Optional fixed UTC offset in minutes (-720 to 840), overrides <paramref name="timeZone"/>.</param>
    /// <param name="userId">Optional target user ID (administrators only, or when authenticating with a server API key).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Screen time report.</returns>
    [HttpGet("Report")]
    [ProducesResponseType(typeof(WatchtimeReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WatchtimeReportDto>> GetReport(
        [FromQuery] int? days = null,
        [FromQuery] string? from = null,
        [FromQuery] string? to = null,
        [FromQuery] string[]? includeItemTypes = null,
        [FromQuery] string? timeZone = null,
        [FromQuery] int? utcOffsetMinutes = null,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        if (!TryParseOptionalDate(from, "from", out var fromDate, out var dateError)
            || !TryParseOptionalDate(to, "to", out var toDate, out dateError))
        {
            return BadRequest(new { error = dateError });
        }

        if (!TryParseItemKinds(includeItemTypes, out var parsedTypes, out var typeError))
        {
            return BadRequest(new { error = typeError });
        }

        var result = await _watchtimeService
            .GetReportAsync(currentUser, userId, days, fromDate, toDate, parsedTypes, timeZone, utcOffsetMinutes, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Returns the most watched items for a user over the requested trailing period, filtered to items visible to the caller.
    /// </summary>
    /// <param name="days">Number of trailing days (default 30).</param>
    /// <param name="limit">Maximum number of items to return (1–100, default 20).</param>
    /// <param name="includeItemTypes">Optional Jellyfin item types filter (e.g. <c>Movie,Series</c>).</param>
    /// <param name="rollupSeries">Whether to roll up episode watch time to their parent series (default true).</param>
    /// <param name="rollupAlbums">Whether to roll up audio track watch time to their parent album (default false).</param>
    /// <param name="userId">Optional target user ID (administrators only, or API key auth).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ranked list of top-watched items.</returns>
    [HttpGet("TopItems")]
    [ProducesResponseType(typeof(IReadOnlyList<WatchtimeTopItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<WatchtimeTopItemDto>>> GetTopItems(
        [FromQuery] int days = 30,
        [FromQuery] int limit = 20,
        [FromQuery] string[]? includeItemTypes = null,
        [FromQuery] bool rollupSeries = true,
        [FromQuery] bool rollupAlbums = false,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        if (!TryParseItemKinds(includeItemTypes, out var parsedTypes, out var typeError))
        {
            return BadRequest(new { error = typeError });
        }

        var result = await _watchtimeService
            .GetTopItemsAsync(currentUser, userId, days, limit, parsedTypes, rollupSeries, rollupAlbums, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Returns paginated recent playback sessions for a user, strictly filtered to items visible to the caller.
    /// </summary>
    /// <param name="startIndex">Zero-based pagination offset (default 0).</param>
    /// <param name="limit">Page size (1–100, default 25).</param>
    /// <param name="days">Optional trailing day limit.</param>
    /// <param name="includeItemTypes">Optional Jellyfin item types filter.</param>
    /// <param name="userId">Optional target user ID (administrators only, or API key auth).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Paginated history response.</returns>
    [HttpGet("History")]
    [ProducesResponseType(typeof(WatchtimeHistoryResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WatchtimeHistoryResponseDto>> GetHistory(
        [FromQuery] int startIndex = 0,
        [FromQuery] int limit = 25,
        [FromQuery] int? days = null,
        [FromQuery] string[]? includeItemTypes = null,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        if (!TryParseItemKinds(includeItemTypes, out var parsedTypes, out var typeError))
        {
            return BadRequest(new { error = typeError });
        }

        var result = await _watchtimeService
            .GetHistoryAsync(currentUser, userId, startIndex, limit, days, parsedTypes, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Deletes recorded watch time for the requesting user (or any user when called by an administrator).
    /// </summary>
    /// <param name="onlyBackfill">When true, deletes only imported backfill data and keeps live-tracked watch time.</param>
    /// <param name="userId">Optional target user ID (administrators only, or API key auth).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Counts of removed daily entries and sessions.</returns>
    [HttpDelete("History")]
    [ProducesResponseType(typeof(WatchtimeClearResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WatchtimeClearResultDto>> ClearHistory(
        [FromQuery] bool onlyBackfill = false,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _watchtimeService
            .ClearHistoryAsync(currentUser, userId, onlyBackfill, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    /// <summary>
    /// Returns the requesting user's effective watch time tracking preferences.
    /// </summary>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>User tracking preferences.</returns>
    [HttpGet("Preferences")]
    [ProducesResponseType(typeof(UserWatchtimePreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UserWatchtimePreferencesDto>> GetPreferences(
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var prefs = await _watchtimeService
            .GetUserPreferencesAsync(currentUser, cancellationToken)
            .ConfigureAwait(false);

        return Ok(prefs);
    }

    /// <summary>
    /// Updates the requesting user's watch time tracking preference (if allowed by the server administrator).
    /// </summary>
    /// <param name="request">Updated tracking preference. Pass null to reset to server default.</param>
    /// <param name="userId">Optional user ID when authenticating with a server API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Updated effective tracking preferences.</returns>
    [HttpPut("Preferences")]
    [ProducesResponseType(typeof(UserWatchtimePreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<UserWatchtimePreferencesDto>> UpdatePreferences(
        [FromBody] UpdateUserWatchtimePreferencesRequestDto request,
        [FromQuery] Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await ResolveCurrentUserAsync(userId).ConfigureAwait(false);
        if (currentUser is null)
        {
            return Unauthorized();
        }

        var result = await _watchtimeService
            .UpdateUserPreferencesAsync(currentUser, request, cancellationToken)
            .ConfigureAwait(false);

        return MapResult(result);
    }

    private async Task<User?> ResolveCurrentUserAsync(Guid? apiKeyUserId)
    {
        var authInfo = await _authorizationContext.GetAuthorizationInfo(HttpContext).ConfigureAwait(false);
        if (authInfo is not null)
        {
            if (authInfo.User is not null)
            {
                return authInfo.User;
            }

            if (authInfo.UserId != Guid.Empty)
            {
                return _userManager.GetUserById(authInfo.UserId);
            }

            if (authInfo.IsApiKey && apiKeyUserId.HasValue && apiKeyUserId.Value != Guid.Empty)
            {
                return _userManager.GetUserById(apiKeyUserId.Value);
            }
        }

        var claimValue = HttpContext?.User?.FindFirstValue("Jellyfin-UserId")
            ?? HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? HttpContext?.User?.FindFirstValue("sub");

        if (Guid.TryParse(claimValue, out var claimUserId) && claimUserId != Guid.Empty)
        {
            return _userManager.GetUserById(claimUserId);
        }

        return null;
    }

    private static bool TryParseOptionalDate(
        string? raw,
        string paramName,
        out DateOnly? parsed,
        out string? errorMessage)
    {
        parsed = null;
        errorMessage = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        if (DateOnly.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var value))
        {
            parsed = value;
            return true;
        }

        errorMessage = $"Parameter '{paramName}' must be in yyyy-MM-dd format.";
        return false;
    }

    private static bool TryParseItemKinds(
        string[]? rawValues,
        out IReadOnlyList<BaseItemKind>? parsed,
        out string? errorMessage)
    {
        parsed = null;
        errorMessage = null;

        if (rawValues is null || rawValues.Length == 0)
        {
            return true;
        }

        var kinds = new List<BaseItemKind>();
        foreach (var entry in rawValues)
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                continue;
            }

            foreach (var token in entry.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!Enum.TryParse<BaseItemKind>(token, ignoreCase: true, out var kind))
                {
                    errorMessage = $"Unknown item type '{token}'.";
                    return false;
                }

                if (!kinds.Contains(kind))
                {
                    kinds.Add(kind);
                }
            }
        }

        parsed = kinds.Count > 0 ? kinds : null;
        return true;
    }

    private ActionResult<T> MapResult<T>(WatchtimeOperationResult<T> result)
    {
        return result.Status switch
        {
            WatchtimeOperationStatus.Ok => Ok(result.Value),
            WatchtimeOperationStatus.NotFound => NotFound(new { error = result.ErrorMessage }),
            WatchtimeOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = result.ErrorMessage }),
            WatchtimeOperationStatus.BadRequest => BadRequest(new { error = result.ErrorMessage }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
