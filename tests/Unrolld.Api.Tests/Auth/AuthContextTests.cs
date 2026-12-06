using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Unrolld.Api.Auth;

namespace Unrolld.Api.Tests.Auth;

public class AuthContextTests
{
    private readonly IHttpContextAccessor _httpContextAccessor = Substitute.For<IHttpContextAccessor>();
    private readonly AuthContext sut;

    public AuthContextTests()
    {
        sut = new AuthContext(_httpContextAccessor);
    }

    [Theory]
    [InlineData("Admin", "Admin", true, true)]
    [InlineData("Moderator", "Moderator", true, true)]
    [InlineData("User", "Admin", true, false)]
    [InlineData("admin", "Admin", true, false)]
    [InlineData("Admin", "Admin", false, false)]
    public void HasRole_OnPrincipal_RequiresAuthenticatedExactRole(
        string claimRole, string requestedRole, bool authenticated, bool expected)
    {
        // Arrange
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, claimRole)],
            authenticated ? "Bearer" : null);
        _httpContextAccessor.HttpContext.Returns(
            new DefaultHttpContext { User = new ClaimsPrincipal(identity) });

        // Act
        bool result = sut.HasRole(requestedRole);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void HasRole_OnMissingContext_ReturnsFalse()
    {
        // Act & Assert
        Assert.False(sut.HasRole("Admin"));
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
}
