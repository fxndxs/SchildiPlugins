using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiStats.Models;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiStats.Controllers;

/// <summary>Shared authorization and result helpers for SchildiStats controllers.</summary>
internal static class ControllerAuthHelper
{
    public static async Task<User?> ResolveCurrentUserAsync(HttpRequest req, IAuthorizationContext auth, IUserManager users)
    {
        var info = await auth.GetAuthorizationInfo(req).ConfigureAwait(false);
        if (info.User is not null) return info.User;
        return info.UserId != Guid.Empty ? users.GetUserById(info.UserId) : null;
    }

    public static ActionResult<T> ToActionResult<T>(ControllerBase c, StatsOperationResult<T> res, int okCode = StatusCodes.Status200OK) =>
        res.Status switch
        {
            StatsOperationStatus.Ok when okCode == StatusCodes.Status201Created => c.StatusCode(StatusCodes.Status201Created, res.Value),
            StatsOperationStatus.Ok => c.Ok(res.Value),
            StatsOperationStatus.BadRequest => c.BadRequest(new { Error = res.Error }),
            StatsOperationStatus.Forbidden => c.StatusCode(StatusCodes.Status403Forbidden, new { Error = res.Error }),
            StatsOperationStatus.NotFound => c.NotFound(new { Error = res.Error }),
            _ => c.StatusCode(StatusCodes.Status500InternalServerError, new { Error = res.Error })
        };
}
