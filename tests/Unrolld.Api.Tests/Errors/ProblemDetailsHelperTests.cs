using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Unrolld.Api.Errors;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Tests.Errors;

public class ProblemDetailsHelperTests
{
    [Theory]
    [InlineData(400, "Bad Request", "https://tools.ietf.org/html/rfc9110#section-15.5.1")]
    [InlineData(401, "Unauthorized", "https://tools.ietf.org/html/rfc9110#section-15.5.2")]
    [InlineData(429, "Too Many Requests", "https://tools.ietf.org/html/rfc6585#section-4")]
    [InlineData(500, StringConstants.InternalError, "https://tools.ietf.org/html/rfc9110#section-15.6.1")]
    public async Task WriteAsync_OnError_WritesProblemContentTypeStatusAndTrace(int status, string title, string type)
    {
        // Arrange
        var context = new DefaultHttpContext { TraceIdentifier = "helper-trace" };
        using var output = new MemoryStream();
        context.Response.Body = output;

        // Act
        await ProblemDetailsHelper.WriteAsync(context, status);

        // Assert
        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        using var body = JsonDocument.Parse(output.ToArray());
        Assert.Equal(status, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(title, body.RootElement.GetProperty("title").GetString());
        Assert.Equal(type, body.RootElement.GetProperty("type").GetString());
        Assert.Equal("helper-trace", body.RootElement.GetProperty("traceId").GetString());
        Assert.Equal(4, body.RootElement.EnumerateObject().Count());
    }

    [Theory]
    [InlineData(null, "Bearer")]
    [InlineData("", "Bearer")]
    [InlineData("Bearer realm=\"api\"", "Bearer realm=\"api\"")]
    public async Task WriteAsync_OnUnauthorized_ProvidesChallengeWithoutReplacingExistingValue(string? existing, string expected)
    {
        // Arrange
        var context = new DefaultHttpContext();
        using var output = new MemoryStream();
        context.Response.Body = output;
        if (existing is not null)
            context.Response.Headers.WWWAuthenticate = existing;

        // Act
        await ProblemDetailsHelper.WriteAsync(context, 401);

        // Assert
        Assert.Equal(expected, context.Response.Headers.WWWAuthenticate.ToString());
    }

    [Fact]
    public void Create_OnUnauthorized_ProvidesBearerChallenge()
    {
        // Arrange
        var context = new DefaultHttpContext();

        // Act
        var problem = ProblemDetailsHelper.Create(context, 401);

        // Assert
        Assert.Equal(401, problem.Status);
        Assert.Equal("Bearer", context.Response.Headers.WWWAuthenticate.ToString());
    }

    [Fact]
    public async Task WriteAsync_OnCurrentActivity_UsesActivityTraceAndRetainsSafeExtras()
    {
        // Arrange
        using var activity = new Activity("unit-problem").Start();
        var context = new DefaultHttpContext { TraceIdentifier = "fallback-trace" };
        using var output = new MemoryStream();
        context.Response.Body = output;
        var extras = new Dictionary<string, object?> { ["errors"] = new[] { "Safe error" } };

        // Act
        await ProblemDetailsHelper.WriteAsync(context, 400, "Safe title", extras);

        // Assert
        using var body = JsonDocument.Parse(output.ToArray());
        Assert.Equal(activity.Id, body.RootElement.GetProperty("traceId").GetString());
        Assert.Equal("Safe title", body.RootElement.GetProperty("title").GetString());
        Assert.Equal("Safe error", body.RootElement.GetProperty("errors")[0].GetString());
    }
}
