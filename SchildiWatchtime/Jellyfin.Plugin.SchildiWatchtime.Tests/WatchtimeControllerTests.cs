using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiWatchtime.Controllers;
using Jellyfin.Plugin.SchildiWatchtime.Models;
using Jellyfin.Plugin.SchildiWatchtime.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiWatchtime.Tests;

public sealed class WatchtimeControllerTests
{
    private readonly Mock<IWatchtimeService> _service = new();
    private readonly Mock<IAuthorizationContext> _authContext = new();
    private readonly Mock<IUserManager> _userManager = new();
    private readonly WatchtimeController _controller;

    public WatchtimeControllerTests()
    {
        _controller = new WatchtimeController(_service.Object, _authContext.Object, _userManager.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [Fact]
    public async Task GetReport_ReturnsUnauthorized_WhenNoUserContextExists()
    {
        _authContext.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync(new AuthorizationInfo { IsAuthenticated = false });

        var response = await _controller.GetReport();
        Assert.IsType<UnauthorizedResult>(response.Result);
    }

    [Fact]
    public async Task GetReport_RejectsInvalidDatesAndItemTypes_AndMapsForbidden()
    {
        var user = UserFactory.CreateUser("Alice");
        _authContext.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync(new AuthorizationInfo { User = user, IsAuthenticated = true });

        var badDate = await _controller.GetReport(from: "not-a-date");
        Assert.IsType<BadRequestObjectResult>(badDate.Result);

        var badType = await _controller.GetReport(includeItemTypes: ["UnknownKind"]);
        Assert.IsType<BadRequestObjectResult>(badType.Result);

        var otherUserId = Guid.NewGuid();
        _service.Setup(s => s.GetReportAsync(
                user,
                otherUserId,
                30,
                null,
                null,
                It.Is<IReadOnlyList<BaseItemKind>?>(k => k != null && k.SequenceEqual(new[] { BaseItemKind.Movie, BaseItemKind.Episode })),
                null,
                null,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(WatchtimeOperationResult<WatchtimeReportDto>.Forbidden("Forbidden"));

        var forbidden = await _controller.GetReport(days: 30, includeItemTypes: ["Movie,Episode"], userId: otherUserId);
        var objResult = Assert.IsType<ObjectResult>(forbidden.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, objResult.StatusCode);
    }

    [Fact]
    public void GetInfo_ReturnsPluginMetadata()
    {
        var dto = new WatchtimePluginInfoDto { PluginName = "SchildiWatchtime", Version = "1.0.0", TrackingEnabled = true };
        _service.Setup(s => s.GetPluginInfo()).Returns(dto);

        var result = _controller.GetInfo();
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(dto, ok.Value);
    }
}
