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
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new RegisterRequest { UserName = "testuser", Email = "test@example.com", Password = "Password1!" };
        var expected = MakeAuthResponse();
        _authService.RegisterAsync(request, ct).Returns(expected);

        // Act
        var result = await sut.Register(request, ct);

        // Assert
        var objectResult = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);
        await _authService.Received(1).RegisterAsync(request, ct);
        Assert.Same(expected, objectResult.Value);
    }

    [Fact]
    public async Task Login_OnSuccess_Returns200WithResponse()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new LoginRequest { UserName = "testuser", Password = "Password1!" };
        var expected = MakeAuthResponse();
        _authService.LoginAsync(request, ct).Returns(expected);

        // Act
        var result = await sut.Login(request, ct);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(expected, okResult.Value);
        await _authService.Received(1).LoginAsync(request, ct);
    }

    [Fact]
    public async Task Refresh_OnSuccess_Returns200WithResponse()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new RefreshTokenRequest { RefreshToken = "some-token" };
        var expected = MakeAuthResponse();
        _authService.RefreshTokenAsync(request, ct).Returns(expected);

        // Act
        var result = await sut.Refresh(request, ct);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(expected, okResult.Value);
        await _authService.Received(1).RefreshTokenAsync(request, ct);
    }

    [Fact]
    public async Task ForgotPassword_OnSuccess_ReturnsOkAndForwardsRequest()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new ForgotPasswordRequest { Email = "test@example.com" };

        // Act
        var result = await sut.ForgotPassword(request, ct);

        // Assert
        Assert.IsType<OkResult>(result);
        await _authService.Received(1).ForgotPasswordAsync(request, ct);
    }

    [Fact]
    public async Task ResetPassword_OnSuccess_ReturnsOkAndForwardsRequest()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new ResetPasswordRequest
        {
            Email = "test@example.com",
            Token = "reset-token",
            NewPassword = "New!Pass1"
        };

        // Act
        var result = await sut.ResetPassword(request, ct);

        // Assert
        Assert.IsType<OkResult>(result);
        await _authService.Received(1).ResetPasswordAsync(request, ct);
    }

    [Fact]
    public async Task Revoke_OnSuccess_ReturnsNoContentAfterLogout()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;

        // Act
        var result = await sut.Revoke(ct);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _authService.Received(1).LogoutAsync(ct);
    }

    [Fact]
    public async Task ChangePassword_OnSuccess_ReturnsNoContentAndPassesRequestToService()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var request = new ChangePasswordRequest { CurrentPassword = "Old!Pass1", NewPassword = "New!Pass1" };

        // Act
        var result = await sut.ChangePassword(request, ct);

        // Assert
        Assert.IsType<NoContentResult>(result);
        await _authService.Received(1).ChangePasswordAsync(request, ct);
    }
}
