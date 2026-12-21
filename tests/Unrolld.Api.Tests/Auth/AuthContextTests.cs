using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Unrolld.Api.Auth;

namespace Unrolld.Api.Tests.Auth;

public class AuthContextTests
{
    private readonly IHttpContextAccessor _httpContextAccessor = Substitute.For<IHttpContextAccessor>();
    private readonly IAuthorizationService _authorization = Substitute.For<IAuthorizationService>();
    private readonly AuthContext sut;

    public AuthContextTests()
    {
        sut = new AuthContext(_httpContextAccessor, _authorization);
    }

    [Fact]
    public void UserId_OnSubjectClaim_ReturnsClaimValue()
    {
        // Arrange
        var identity = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, "user-1")]);
        _httpContextAccessor.HttpContext.Returns(
            new DefaultHttpContext { User = new ClaimsPrincipal(identity) });

        // Act
        var userId = sut.UserId;

        // Assert
        Assert.Equal("user-1", userId);
    }

    [Fact]
    public void UserId_OnMissingSubjectClaim_ReturnsNull()
    {
        // Arrange
        _httpContextAccessor.HttpContext.Returns(
            new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) });

        // Act
        var userId = sut.UserId;

        // Assert
        Assert.Null(userId);
    }

    [Fact]
    public void UserId_OnMissingHttpContext_ReturnsNull()
    {
        // Arrange
        _httpContextAccessor.HttpContext.Returns((HttpContext?)null);

        // Act
        var userId = sut.UserId;

        // Assert
        Assert.Null(userId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IsAuthorizedAsync_OnAuthenticatedPrincipal_ReturnsPolicyResult(bool permitted)
    {
        const string policy = "test-policy";
        var principal = new ClaimsPrincipal(new ClaimsIdentity("test"));
        _httpContextAccessor.HttpContext.Returns(new DefaultHttpContext { User = principal });
        _authorization.AuthorizeAsync(principal, null, policy)
            .Returns(permitted ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        var result = await sut.IsAuthorizedAsync(policy);

        Assert.Equal(permitted, result);
    }

    [Fact]
    public async Task IsAuthorizedAsync_OnUnauthenticatedPrincipal_DeniesWithoutPolicyCheck()
    {
        _httpContextAccessor.HttpContext.Returns(new DefaultHttpContext());

        var result = await sut.IsAuthorizedAsync("test-policy");

        Assert.False(result);
        Assert.Empty(_authorization.ReceivedCalls());
    }
}
