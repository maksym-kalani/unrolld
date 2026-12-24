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
    private readonly ProblemDetailsJwtBearerEvents sut = new(Substitute.For<UserManager<AppUser>>(
        Substitute.For<IUserStore<AppUser>>(), null, null, null, null, null, null, null, null));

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
