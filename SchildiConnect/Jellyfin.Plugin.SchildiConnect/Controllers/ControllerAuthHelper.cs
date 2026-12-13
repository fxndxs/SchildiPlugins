using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiConnect.Models;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.SchildiConnect.Controllers;

/// <summary>Shared authorization and operation-result helpers for SchildiConnect controllers.</summary>
internal static class ControllerAuthHelper
{
    public static async Task<User?> ResolveCurrentUserAsync(
        HttpRequest request,
        IAuthorizationContext authorizationContext,
        IUserManager userManager)
    {
        var auth = await authorizationContext.GetAuthorizationInfo(request).ConfigureAwait(false);
        if (auth.User is not null)
        {
            return auth.User;
        }

        return auth.UserId != Guid.Empty ? userManager.GetUserById(auth.UserId) : null;
    }

    public static ActionResult<T> ToActionResult<T>(
        ControllerBase controller,
        ConnectOperationResult<T> result,
        int successStatusCode = StatusCodes.Status200OK)
    {
        return result.Status switch
        {
            ConnectOperationStatus.Ok when successStatusCode == StatusCodes.Status201Created
                => controller.StatusCode(StatusCodes.Status201Created, result.Value),
            ConnectOperationStatus.Ok => controller.Ok(result.Value),
            ConnectOperationStatus.BadRequest => controller.BadRequest(new { Error = result.Error }),
            ConnectOperationStatus.Forbidden => controller.StatusCode(StatusCodes.Status403Forbidden, new { Error = result.Error }),
            ConnectOperationStatus.NotFound => controller.NotFound(new { Error = result.Error }),
            _ => controller.StatusCode(StatusCodes.Status500InternalServerError, new { Error = result.Error })
        };
    }

    public static IActionResult ToNoContentResult(ControllerBase controller, ConnectOperationResult<bool> result)
    {
        return result.Status switch
        {
            ConnectOperationStatus.Ok => controller.NoContent(),
            ConnectOperationStatus.BadRequest => controller.BadRequest(new { Error = result.Error }),
            ConnectOperationStatus.Forbidden => controller.StatusCode(StatusCodes.Status403Forbidden, new { Error = result.Error }),
            ConnectOperationStatus.NotFound => controller.NotFound(new { Error = result.Error }),
            _ => controller.StatusCode(StatusCodes.Status500InternalServerError, new { Error = result.Error })
        };
    }
}
