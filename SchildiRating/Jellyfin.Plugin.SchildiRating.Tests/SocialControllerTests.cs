using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.SchildiRating.Controllers;
using Jellyfin.Plugin.SchildiRating.Models;
using Jellyfin.Plugin.SchildiRating.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.SchildiRating.Tests;

public sealed class SocialControllerTests
{
    private readonly Mock<ISocialService> _socialService = new();
    private readonly Mock<IAuthorizationContext> _authContext = new();
    private readonly Mock<IUserManager> _userManager = new();
    private readonly SocialController _controller;

    public SocialControllerTests()
    {
        _controller = new SocialController(_socialService.Object, _authContext.Object, _userManager.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [Fact]
    public async Task GetItemSocial_ReturnsUnauthorized_WhenNoUserContextExists()
    {
        _authContext.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync(new AuthorizationInfo { IsAuthenticated = false });

        var response = await _controller.GetItemSocial(Guid.NewGuid());

        Assert.IsType<UnauthorizedResult>(response.Result);
    }

    [Fact]
    public async Task GetPopularItems_ParsesCommaSeparatedItemTypes_AndRejectsUnknownTypes()
    {
        var user = new User("Alice", "default", "default");
        _authContext.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync(new AuthorizationInfo { User = user, IsAuthenticated = true });

        IReadOnlyList<BaseItemKind>? capturedKinds = null;
        _socialService
            .Setup(s => s.GetPopularItemsAsync(user, 15, It.IsAny<IReadOnlyList<BaseItemKind>?>(), false, It.IsAny<CancellationToken>()))
            .Callback<User, int, IReadOnlyList<BaseItemKind>?, bool, CancellationToken>((_, _, kinds, _, _) => capturedKinds = kinds)
            .ReturnsAsync([]);

        var okResponse = await _controller.GetPopularItems(limit: 15, includeItemTypes: ["Movie,Series"]);
        Assert.IsType<OkObjectResult>(okResponse.Result);
        Assert.NotNull(capturedKinds);
        Assert.Equal([BaseItemKind.Movie, BaseItemKind.Series], capturedKinds);

        var badResponse = await _controller.GetPopularItems(limit: 15, includeItemTypes: ["NotARealType"]);
        Assert.IsType<BadRequestObjectResult>(badResponse.Result);
    }

    [Fact]
    public async Task CreateComment_Returns201Created_OnSuccess()
    {
        var user = new User("Alice", "default", "default");
        var itemId = Guid.NewGuid();
        var createdDto = new ItemCommentDto
        {
            Id = Guid.NewGuid(),
            ItemId = itemId,
            UserId = user.Id,
            UserName = user.Username,
            Text = "Super Film!"
        };

        _authContext.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync(new AuthorizationInfo { User = user, IsAuthenticated = true });
        _socialService
            .Setup(s => s.CreateCommentAsync(user, itemId, It.IsAny<CreateCommentRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SocialOperationResult<ItemCommentDto>.Ok(createdDto));

        var response = await _controller.CreateComment(itemId, new CreateCommentRequestDto { Text = "Super Film!" });

        var objectResult = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);
        Assert.Equal(createdDto, objectResult.Value);
    }

    [Fact]
    public async Task ApiKeyRequest_AllowsExplicitUserIdQueryParameter()
    {
        var targetUser = new User("TargetUser", "default", "default");
        _authContext.Setup(a => a.GetAuthorizationInfo(It.IsAny<HttpContext>()))
            .ReturnsAsync(new AuthorizationInfo { IsApiKey = true, IsAuthenticated = true });
        _userManager.Setup(m => m.GetUserById(targetUser.Id)).Returns(targetUser);
        _socialService
            .Setup(s => s.GetUserPreferencesAsync(targetUser, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserSocialPreferencesDto { ShareFavorites = true, ShareLikes = true });

        var response = await _controller.GetPreferences(userId: targetUser.Id);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        var dto = Assert.IsType<UserSocialPreferencesDto>(ok.Value);
        Assert.True(dto.ShareFavorites);
    }
}
