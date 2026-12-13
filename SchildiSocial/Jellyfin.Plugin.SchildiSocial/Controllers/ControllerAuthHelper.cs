using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiSocial.Models;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiSocial.Controllers;

/// <summary>Shared authorization and result-mapping helpers for SchildiSocial controllers.</summary>
internal static class ControllerAuthHelper
{
    public static async Task<User?> ResolveCurrentUserAsync(HttpRequest req, IAuthorizationContext auth, IUserManager users)
    {
        var info = await auth.GetAuthorizationInfo(req).ConfigureAwait(false);
        if (info.User is not null) return info.User;
        return info.UserId != Guid.Empty ? users.GetUserById(info.UserId) : null;
    }

    public static ActionResult<T> ToActionResult<T>(ControllerBase c, SocialOperationResult<T> res, int okCode = StatusCodes.Status200OK) =>
        res.Status switch
        {
            SocialOperationStatus.Ok when okCode == StatusCodes.Status201Created => c.StatusCode(StatusCodes.Status201Created, res.Value),
            SocialOperationStatus.Ok => c.Ok(res.Value),
            SocialOperationStatus.BadRequest => c.BadRequest(new { Error = res.Error }),
            SocialOperationStatus.Forbidden => c.StatusCode(StatusCodes.Status403Forbidden, new { Error = res.Error }),
            SocialOperationStatus.NotFound => c.NotFound(new { Error = res.Error }),
            _ => c.StatusCode(StatusCodes.Status500InternalServerError, new { Error = res.Error })
        };

    public static IActionResult ToNoContentResult(ControllerBase c, SocialOperationResult<bool> res) =>
        res.Status switch
        {
            SocialOperationStatus.Ok => c.NoContent(),
            SocialOperationStatus.BadRequest => c.BadRequest(new { Error = res.Error }),
            SocialOperationStatus.Forbidden => c.StatusCode(StatusCodes.Status403Forbidden, new { Error = res.Error }),
            SocialOperationStatus.NotFound => c.NotFound(new { Error = res.Error }),
            _ => c.StatusCode(StatusCodes.Status500InternalServerError, new { Error = res.Error })
        };
}
