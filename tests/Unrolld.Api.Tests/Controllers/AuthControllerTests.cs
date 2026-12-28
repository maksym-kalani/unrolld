using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public class AuthControllerTests
{
    private readonly IAuthService _authService = Substitute.For<IAuthService>();
    private readonly AuthController sut;

    public AuthControllerTests()
    {
        sut = new AuthController(_authService);
    }

    private static AuthResponse MakeAuthResponse() => new()
    {
        AccessToken = "access-token",
        RefreshToken = "refresh-token",
        ExpiresAt = DateTime.UtcNow.AddHours(1),
    };

    [Fact]
    public async Task Register_OnSuccess_Returns201WithResponse()
    {
        // Arrange
        var request = new RegisterRequest { UserName = "testuser", Email = "test@example.com", Password = "Password1!" };
        var expected = MakeAuthResponse();
        _authService.RegisterAsync(request).Returns(expected);

        // Act
        var result = await sut.Register(request);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);
        Assert.Same(expected, objectResult.Value);
    }

    [Fact]
    public async Task Login_OnSuccess_Returns200WithResponse()
    {
        // Arrange
        var request = new LoginRequest { UserName = "testuser", Password = "Password1!" };
        var expected = MakeAuthResponse();
        _authService.LoginAsync(request).Returns(expected);

        // Act
        var result = await sut.Login(request);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(expected, okResult.Value);
    }

    [Fact]
    public async Task Refresh_OnSuccess_Returns200WithResponse()
    {
        // Arrange
        var request = new RefreshTokenRequest { RefreshToken = "some-token" };
        var expected = MakeAuthResponse();
        _authService.RefreshTokenAsync(request).Returns(expected);

        // Act
        var result = await sut.Refresh(request);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(expected, okResult.Value);
    }

    [Fact]
    public async Task ForgotPassword_OnSuccess_ReturnsOkAndForwardsRequest()
    {
        // Arrange
        var request = new ForgotPasswordRequest { Email = "test@example.com" };

        // Act
        var result = await sut.ForgotPassword(request);

        // Assert
        Assert.IsType<OkResult>(result);
        await _authService.Received(1).ForgotPasswordAsync(request);
    }

    [Fact]
    public async Task ResetPassword_OnSuccess_ReturnsOkAndForwardsRequest()
    {
        // Arrange
        var request = new ResetPasswordRequest
        {
            Email = "test@example.com",
            Token = "reset-token",
            NewPassword = "New!Pass1"
        };

        // Act
        var result = await sut.ResetPassword(request);

        // Assert
        Assert.IsType<OkResult>(result);
        await _authService.Received(1).ResetPasswordAsync(request);
    }

    [Fact]
    public async Task Revoke_OnSuccess_ReturnsNoContentAndPassesRequestToService()
    {
        // Arrange
        var request = new RefreshTokenRequest { RefreshToken = "some-token" };

        // Act
        var result = await sut.Revoke(request);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _authService.Received(1).RevokeRefreshTokenAsync(request);
    }

    [Fact]
    public async Task ChangePassword_OnSuccess_ReturnsNoContentAndPassesRequestToService()
    {
        // Arrange
        var request = new ChangePasswordRequest { CurrentPassword = "Old!Pass1", NewPassword = "New!Pass1" };

        // Act
        var result = await sut.ChangePassword(request);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _authService.Received(1).ChangePasswordAsync(request);
    }
}
