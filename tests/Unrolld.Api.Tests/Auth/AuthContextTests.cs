using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Unrolld.Api.Auth;
using Unrolld.Business.Constants;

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

    [Theory]
    [InlineData("21", 21L)]
    [InlineData("2147483648", 2147483648L)]
    [InlineData("9223372036854775807", long.MaxValue)]
    public void UserId_OnSubjectClaim_ReturnsNumericValue(string subject, long expected)
    {
        // Arrange
        var identity = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, subject)]);
        _httpContextAccessor.HttpContext.Returns(
            new DefaultHttpContext { User = new ClaimsPrincipal(identity) });

        // Act
        var userId = sut.UserId;

        // Assert
        Assert.Equal(expected, userId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("user-1")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData(" 21 ")]
    [InlineData("9223372036854775808")]
    public void UserId_OnInvalidSubjectClaim_ReturnsNull(string subject)
    {
        // Arrange
        _httpContextAccessor.HttpContext.Returns(new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, subject)])),
        });

        // Act & Assert
        Assert.Null(sut.UserId);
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
    [InlineData("current-stamp")]
    [InlineData(null)]
    public void SecurityStamp_OnPresentContext_ReturnsClaimOrNull(string? stamp)
    {
        // Arrange
        var identity = new ClaimsIdentity(stamp is null ? [] : [new Claim(StringConstants.SecurityStampClaim, stamp)]);
        _httpContextAccessor.HttpContext.Returns(new DefaultHttpContext { User = new ClaimsPrincipal(identity) });

        // Act
        var result = sut.SecurityStamp;

        // Assert
        Assert.Equal(stamp, result);
    }

    [Fact]
    public void SecurityStamp_OnMissingHttpContext_ReturnsNull()
    {
        // Arrange
        _httpContextAccessor.HttpContext.Returns((HttpContext?)null);

        // Act
        var result = sut.SecurityStamp;

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task IsAuthorizedAsync_OnMissingHttpContext_DeniesWithoutPolicyCheck()
    {
        // Arrange
        _httpContextAccessor.HttpContext.Returns((HttpContext?)null);

        // Act
        var result = await sut.IsAuthorizedAsync("test-policy");

        // Assert
        Assert.False(result);
        Assert.Empty(_authorization.ReceivedCalls());
    }

    [Fact]
    public async Task IsAuthorizedAsync_OnLaterAuthenticatedIdentity_ChecksPolicyForWholePrincipal()
    {
        // Arrange
        var principal = new ClaimsPrincipal([new ClaimsIdentity(), new ClaimsIdentity("test")]);
        _httpContextAccessor.HttpContext.Returns(new DefaultHttpContext { User = principal });
        _authorization.AuthorizeAsync(principal, null, "test-policy").Returns(AuthorizationResult.Success());

        // Act
        var result = await sut.IsAuthorizedAsync("test-policy");

        // Assert
        Assert.True(result);
        await _authorization.Received(1).AuthorizeAsync(principal, null, "test-policy");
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
