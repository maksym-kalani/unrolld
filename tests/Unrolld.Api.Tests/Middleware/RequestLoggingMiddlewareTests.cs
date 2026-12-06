using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Middleware;

namespace Unrolld.Api.Tests.Middleware;

public sealed class RequestLoggingMiddlewareTests
{
    private readonly ILogger<RequestLoggingMiddleware> logger = Substitute.For<ILogger<RequestLoggingMiddleware>>();
    private readonly ILoggerFactory loggerFactory = Substitute.For<ILoggerFactory>();
    private readonly RequestDelegate next = Substitute.For<RequestDelegate>();
    private readonly RequestLoggingMiddleware sut;

    public RequestLoggingMiddlewareTests()
    {
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        loggerFactory.CreateLogger(typeof(ExceptionHandlingMiddleware).FullName!)
            .Returns(Substitute.For<ILogger<ExceptionHandlingMiddleware>>());
        next(Arg.Any<HttpContext>()).Returns(Task.CompletedTask);
        sut = new RequestLoggingMiddleware(next, logger, loggerFactory);
    }

    [Fact]
    public async Task InvokeAsync_OnDownstreamFailure_RestoresResponseStream()
    {
        // Arrange
        var feature = Substitute.For<IHttpResponseFeature>();
        feature.HasStarted.Returns(true);
        var context = new DefaultHttpContext();
        context.Features.Set(feature);
        using var output = new MemoryStream();
        context.Response.Body = output;
        next(context).Returns(Task.FromException(new InvalidOperationException("private")));

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => sut.InvokeAsync(context));

        // Assert
        Assert.Same(output, context.Response.Body);
    }

    [Theory]
    [InlineData("Password")]
    [InlineData("currentPassword")]
    [InlineData("newPassword")]
    [InlineData("token")]
    [InlineData("secret")]
    [InlineData("apiKey")]
    [InlineData("accessToken")]
    [InlineData("refreshToken")]
    public async Task InvokeAsync_OnSensitiveRequestField_MasksLoggedValue(string field)
    {
        // Arrange
        var json = "{\"" + field + "\":\"private-value\"}";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Request body:");
        Assert.Contains("***", log);
        Assert.DoesNotContain("private-value", log);
    }

    [Theory]
    [InlineData("currentPassword", ":", false)]
    [InlineData("newPassword", ":", false)]
    [InlineData("currentPassword", " : ", false)]
    [InlineData("newPassword", " : ", false)]
    [InlineData("currentPassword", ":", true)]
    [InlineData("newPassword", ":", true)]
    [InlineData("currentPassword", " \t\r\n : \n", true)]
    [InlineData("newPassword", " \t\r\n : \n", true)]
    public async Task InvokeAsync_OnValidPasswordJson_MasksWholePassword(
        string field, string separator, bool escapedQuote)
    {
        // Arrange
        var suffix = Guid.NewGuid().ToString("N");
        var encodedPassword = (escapedQuote ? "Aa1!\\\"" : "Aa1!") + suffix;
        var json = "{\"" + field + "\"" + separator + "\"" + encodedPassword + "\"}";
        using var document = JsonDocument.Parse(json);
        var password = document.RootElement.GetProperty(field).GetString()!;
        Assert.True(password.Length is >= 8 and <= 128);
        Assert.True(password.Any(char.IsUpper) && password.Any(char.IsLower)
            && password.Any(char.IsDigit) && password.Any(character => !char.IsLetterOrDigit(character)));
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Request body:");
        Assert.False(log.Contains(password, StringComparison.Ordinal), "The full password must be masked.");
        Assert.False(log.Contains(suffix, StringComparison.Ordinal), "The password suffix must be masked.");
        Assert.Contains("***", log);
        Assert.Equal(0, body.Position);
        Assert.True(Encoding.UTF8.GetString(body.ToArray()) == json, "Logging must not change the request.");
        await next.Received(1)(context);
    }

    [Theory]
    [InlineData("current\\u0050assword")]
    [InlineData("NEW\\u0050ASSWORD")]
    public async Task InvokeAsync_OnEscapedSensitivePropertyName_MasksLoggedValue(string encodedField)
    {
        // Arrange
        var secret = "Aa1!" + Guid.NewGuid().ToString("N");
        var json = "{\"" + encodedField + "\":\"" + secret + "\",\"name\":\"visible-value\"}";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Request body:");
        Assert.False(log.Contains(secret, StringComparison.Ordinal), "Escaped property names must be masked.");
        Assert.Contains("***", log);
        Assert.Contains("visible-value", log);
    }

    [Theory]
    [InlineData("currentPassword")]
    [InlineData("newPassword")]
    public async Task InvokeAsync_OnNestedAndDuplicateSensitiveFields_MasksEveryOccurrence(string field)
    {
        // Arrange
        var secret = "Aa1!" + Guid.NewGuid().ToString("N");
        var json = "{\"name\":\"visible-value\",\"" + field + "\":\"" + secret
            + "\",\"" + field + "\" : \"" + secret + "\",\"items\":[{\""
            + field.ToUpperInvariant() + "\":\"" + secret + "\"}]}";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Request body:");
        Assert.False(log.Contains(secret, StringComparison.Ordinal), "All sensitive occurrences must be masked.");
        Assert.Contains("visible-value", log);
        Assert.Equal(3, log.Split("***", StringSplitOptions.None).Length - 1);
    }

    [Theory]
    [InlineData("currentPassword")]
    [InlineData("newPassword")]
    public async Task InvokeAsync_OnDeeplyNestedSensitiveField_MasksLoggedValue(string field)
    {
        // Arrange
        var secret = "Aa1!" + Guid.NewGuid().ToString("N");
        var json = new string('[', 80) + "{\"" + field + "\" : \"" + secret + "\"}" + new string(']', 80);
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Request body:");
        Assert.False(log.Contains(secret, StringComparison.Ordinal), "Deeply nested sensitive fields must be masked.");
        Assert.Contains("***", log);
    }

    [Theory]
    [InlineData("currentPassword")]
    [InlineData("newPassword")]
    public async Task InvokeAsync_OnStructuredSensitiveValue_MasksValueAndPreservesOtherText(string field)
    {
        // Arrange
        var secret = "Aa1!" + Guid.NewGuid().ToString("N");
        var json = "{\"name\" : \"café 雪\",\"" + field + "\" : [{\"value\":\"" + secret
            + "\"}],\"count\":12,\"enabled\":true,\"other\":null}";
        var expected = "{\"name\" : \"café 雪\",\"" + field
            + "\" : \"***\",\"count\":12,\"enabled\":true,\"other\":null}";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Request body:");
        Assert.False(log.Contains(secret, StringComparison.Ordinal), "The complete sensitive value must be masked.");
        Assert.EndsWith(expected, log);
    }

    [Theory]
    [InlineData("currentPassword")]
    [InlineData("newPassword")]
    public async Task InvokeAsync_OnMalformedSensitiveJson_RetainsExistingMasking(string field)
    {
        // Arrange
        var secret = "Aa1!" + Guid.NewGuid().ToString("N");
        var json = "{\"name\":\"visible-value\",\"" + field + "\":\"" + secret + "\"";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Request body:");
        Assert.False(log.Contains(secret, StringComparison.Ordinal), "The existing malformed-input mask must remain.");
        Assert.Contains("***", log);
        Assert.Contains("visible-value", log);
        await next.Received(1)(context);
    }

    [Fact]
    public async Task InvokeAsync_OnNonSensitiveRequestField_PreservesLoggedValue()
    {
        // Arrange
        const string json = """{"name":"visible-value"}""";
        logger.IsEnabled(LogLevel.Information).Returns(true);
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Contains("visible-value", GetBodyLog("Request body:"));
        var informationLogs = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)
            && call.GetArguments()[0] is LogLevel.Information).ToList();
        Assert.Equal(2, informationLogs.Count);
        Assert.Contains(informationLogs, call => call.GetArguments()[2]!.ToString()!
            .Contains("responded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvokeAsync_OnLargeSensitiveResponse_MasksLogWithoutChangingBody()
    {
        // Arrange
        var json = "{\"name\":\"" + new string('a', 100_000) + "\",\"password\":\"secret-value\"}";
        using var output = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Response.Body = output;
        next(context).Returns(call => call.Arg<HttpContext>().Response.WriteAsync(json, CancellationToken.None));

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var log = GetBodyLog("Response body:");
        Assert.Contains("***", log);
        Assert.DoesNotContain("secret-value", log);
        Assert.Equal(json, Encoding.UTF8.GetString(output.ToArray()));
    }

    private string GetBodyLog(string marker)
    {
        var log = Assert.Single(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log)
            && call.GetArguments()[0] is LogLevel.Debug
            && call.GetArguments()[2]?.ToString()?.Contains(marker, StringComparison.Ordinal) == true);
        return log.GetArguments()[2]!.ToString()!;
    }
}
