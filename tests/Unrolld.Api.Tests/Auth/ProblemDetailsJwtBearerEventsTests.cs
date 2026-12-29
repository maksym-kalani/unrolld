using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using NSubstitute;
using Unrolld.Api.Auth;
using Unrolld.Business.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Api.Tests.Auth;

public sealed class ProblemDetailsJwtBearerEventsTests
{
    private static readonly AuthenticationScheme Scheme = new("Bearer", null, typeof(JwtBearerHandler));
    private readonly UserManager<User> userManager = Substitute.For<UserManager<User>>(
        Substitute.For<IUserStore<User>>(), null, null, null, null, null, null, null, null);
    private readonly ProblemDetailsJwtBearerEvents sut;

    public ProblemDetailsJwtBearerEventsTests()
    {
        sut = new ProblemDetailsJwtBearerEvents(userManager);
    }

    [Theory]
    [InlineData("nullprincipal")]
    [InlineData("missingsubject")]
    [InlineData("emptysubject")]
    [InlineData("missingstamp")]
    public async Task TokenValidated_OnMissingRequiredClaim_FailsWithoutAccountLookup(string category)
    {
        // Arrange
        ClaimsPrincipal? principal = category switch
        {
            "nullprincipal" => null,
            "missingsubject" => new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(StringConstants.SecurityStampClaim, "stamp")])),
            "emptysubject" => new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(JwtRegisteredClaimNames.Sub, ""), new Claim(StringConstants.SecurityStampClaim, "stamp")])),
            "missingstamp" => new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, "21")])),
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };
        var context = new TokenValidatedContext(new DefaultHttpContext(), Scheme, new JwtBearerOptions())
        {
            Principal = principal
        };

        // Act
        await sut.TokenValidated(context);

        // Assert
        Assert.Equal("Missing required claims.", context.Result?.Failure?.Message);
        await userManager.DidNotReceive().FindByIdAsync(Arg.Any<string>());
    }

    [Theory]
    [InlineData("user-1")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("9223372036854775808")]
    public async Task TokenValidated_OnInvalidNumericSubject_FailsWithoutAccountLookup(string subject)
    {
        // Arrange
        var context = new TokenValidatedContext(new DefaultHttpContext(), Scheme, new JwtBearerOptions())
        {
            Principal = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim(JwtRegisteredClaimNames.Sub, subject),
                new Claim(StringConstants.SecurityStampClaim, "stamp")])),
        };

        // Act
        await sut.TokenValidated(context);

        // Assert
        Assert.Equal("Missing required claims.", context.Result?.Failure?.Message);
        await userManager.DidNotReceive().FindByIdAsync(Arg.Any<string>());
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, "different-stamp")]
    [InlineData(true, null)]
    [InlineData(true, "stamp")]
    [InlineData(true, "")]
    public async Task TokenValidated_OnAccountStamp_RejectsMissingOrMismatchedAccount(bool found, string? stamp)
    {
        // Arrange
        var tokenStamp = stamp == "" ? "" : "stamp";
        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(JwtRegisteredClaimNames.Sub, "21"), new Claim(StringConstants.SecurityStampClaim, tokenStamp)]));
        var context = new TokenValidatedContext(new DefaultHttpContext(), Scheme, new JwtBearerOptions())
        {
            Principal = principal
        };
        userManager.FindByIdAsync("21").Returns(found ? new User { SecurityStamp = stamp } : null);

        // Act
        await sut.TokenValidated(context);

        // Assert
        if (found && stamp == tokenStamp)
        {
            Assert.Null(context.Result);
            Assert.Same(principal, context.Principal);
        }
        else
        {
            Assert.Equal("Security stamp mismatch.", context.Result?.Failure?.Message);
        }
        await userManager.Received(1).FindByIdAsync("21");
    }

    [Fact]
    public async Task Challenge_OnAuthenticationFailure_WritesSafeUnauthorizedProblem()
    {
        // Arrange
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "callback-trace" };
        context.Response.Body = output;
        var challenge = new JwtBearerChallengeContext(context, Scheme, new JwtBearerOptions(), new AuthenticationProperties())
        {
            Error = "private-canary",
            ErrorDescription = "private-canary"
        };

        // Act
        await sut.Challenge(challenge);

        // Assert
        Assert.True(challenge.Handled);
        Assert.Equal("Bearer", context.Response.Headers.WWWAuthenticate.ToString());
        AssertProblem(context, output, 401, StringConstants.AuthenticationRequired);
    }

    [Fact]
    public async Task Forbidden_OnAuthorizationFailure_WritesSafeForbiddenProblem()
    {
        // Arrange
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "callback-trace" };
        context.Response.Body = output;
        var forbidden = new ForbiddenContext(context, Scheme, new JwtBearerOptions());

        // Act
        await sut.Forbidden(forbidden);

        // Assert
        Assert.Empty(context.Response.Headers.WWWAuthenticate.ToString());
        AssertProblem(context, output, 403, StringConstants.InsufficientPermissions);
    }

    private static void AssertProblem(HttpContext context, MemoryStream output, int status, string title)
    {
        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        using var body = JsonDocument.Parse(output.ToArray());
        Assert.Equal(status, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status),
            body.RootElement.GetProperty("title").GetString());
        Assert.Equal(title, body.RootElement.GetProperty("detail").GetString());
        Assert.Equal("callback-trace", body.RootElement.GetProperty("traceId").GetString());
        Assert.DoesNotContain("private-canary", body.RootElement.GetRawText());
    }
}
