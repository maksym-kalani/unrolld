using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Business.Exceptions;
using Unrolld.Controllers;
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
    [InlineData("token")]
    [InlineData("secret")]
    [InlineData("apiKey")]
    [InlineData("accessToken")]
    [InlineData("refreshToken")]
    [InlineData("currentPassword")]
    [InlineData("NEWPASSWORD")]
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvokeAsync_OnNestedValidJson_StructurallyMasksCompleteCredentialValues(bool response)
    {
        var sentinel = "synthetic-credential-\"-\\-tail";
        var encoded = JsonSerializer.Serialize(sentinel);
        var json = "{\"visible\":\"kept\",\"items\":[{\"currentPass\\u0077ord\":" + encoded
            + ",\"NEWPassword\":{\"nested\":" + encoded + "},\"Token\":[" + encoded
            + "],\"password\":17,\"secret\":true,\"apiKey\":null,\"accessToken\":" + encoded
            + ",\"refreshToken\":" + encoded + "}]}";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        using var output = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = response ? 0 : body.Length;
        context.Response.Body = output;
        if (response)
            next(context).Returns(call => call.Arg<HttpContext>().Response.WriteAsync(json, CancellationToken.None));

        await sut.InvokeAsync(context);

        var log = GetBodyLog(response ? "Response body:" : "Request body:");
        var loggedBody = log[(log.IndexOf("body: ", StringComparison.Ordinal) + 6)..];
        Assert.True(!loggedBody.Contains("synthetic-credential", StringComparison.Ordinal), "Synthetic credential must be absent.");
        using var masked = JsonDocument.Parse(loggedBody);
        Assert.True(masked.RootElement.GetProperty("visible").GetString() == "kept");
        var fields = masked.RootElement.GetProperty("items")[0].EnumerateObject().ToArray();
        Assert.Equal(8, fields.Length);
        Assert.All(fields, field => Assert.True(field.Value.ValueKind == JsonValueKind.String
            && field.Value.GetString() == "***", "Complete sensitive values must be masked."));
        Assert.Equal(0, body.Position);
        if (response)
            Assert.True(json == Encoding.UTF8.GetString(output.ToArray()), "Logging must not change the HTTP body.");
    }

    [Fact]
    public async Task InvokeAsync_OnJsonRequestBeyondParserDepth_SuppressesBodyWithoutChangingRequest()
    {
        var json = new string('[', 65) + "0" + new string(']', 65);
        Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse(json));
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.ContentType = "application/json";
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        await sut.InvokeAsync(context);

        var log = GetBodyLog("Request body:");
        Assert.True(log.EndsWith("[JSON body omitted]", StringComparison.Ordinal), "Rejected JSON body must be suppressed.");
        Assert.False(log.Contains(json, StringComparison.Ordinal));
        Assert.Same(body, context.Request.Body);
        Assert.Equal(0, body.Position);
        await next.Received(1)(context);
    }

    [Fact]
    public async Task InvokeAsync_OnInvalidJsonRequest_SuppressesBody()
    {
        const string json = "{\"name\":";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.ContentType = "application/json";
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        await sut.InvokeAsync(context);

        var log = GetBodyLog("Request body:");
        Assert.EndsWith("[JSON body omitted]", log, StringComparison.Ordinal);
        Assert.False(log.Contains(json, StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvokeAsync_OnNonSensitiveRequestField_PreservesLoggedValue()
    {
        // Arrange
        const string json = """{"name":"visible-value"}""";
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Contains("visible-value", GetBodyLog("Request body:"));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvokeAsync_OnDebugDisabled_PreservesBodiesAndHonorsInformationLevel(bool informationEnabled)
    {
        // Arrange
        logger.IsEnabled(LogLevel.Debug).Returns(false);
        logger.IsEnabled(LogLevel.Information).Returns(informationEnabled);
        using var body = new MemoryStream(Encoding.UTF8.GetBytes("request content"));
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "level-trace" };
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;
        context.Response.Body = output;
        next(context).Returns(call => call.Arg<HttpContext>().Response.WriteAsync("response content", CancellationToken.None));

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Empty(GetLogMessages(LogLevel.Debug));
        var information = GetLogMessages(LogLevel.Information).ToArray();
        Assert.Equal(informationEnabled ? 2 : 0, information.Length);
        Assert.All(information, message => Assert.Contains("level-trace", message));
        Assert.Equal(0, body.Position);
        Assert.Equal("response content", Encoding.UTF8.GetString(output.ToArray()));
        Assert.Same(output, context.Response.Body);
        await next.Received(1)(context);
    }

    [Fact]
    public async Task InvokeAsync_OnDebugLevelChange_SuppressesPreparedBodyAndHeaderLogs()
    {
        // Arrange
        logger.IsEnabled(LogLevel.Debug).Returns(true, false, false, true, false);
        using var body = new MemoryStream(Encoding.UTF8.GetBytes("request content"));
        using var output = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;
        context.Request.Headers["X-Visible"] = "header content";
        context.Response.Body = output;
        next(context).Returns(call => call.Arg<HttpContext>().Response.WriteAsync("response content", CancellationToken.None));

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Empty(GetLogMessages(LogLevel.Debug));
        Assert.Equal(0, body.Position);
        Assert.Equal("response content", Encoding.UTF8.GetString(output.ToArray()));
        Assert.Same(output, context.Response.Body);
        await next.Received(1)(context);
    }

    [Fact]
    public async Task InvokeAsync_OnCurrentActivity_UsesActivityTraceForRequestAndResponseLogs()
    {
        // Arrange
        using var activity = new Activity("unit-request").Start();
        logger.IsEnabled(LogLevel.Information).Returns(true);
        using var body = new MemoryStream(Encoding.UTF8.GetBytes("request content"));
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "fallback-trace" };
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;
        context.Response.Body = output;
        next(context).Returns(call => call.Arg<HttpContext>().Response.WriteAsync("response content", CancellationToken.None));

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var logs = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).ToArray();
        Assert.Equal(5, logs.Length);
        Assert.All(logs, call =>
        {
            var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(call.GetArguments()[2]);
            Assert.Contains(new KeyValuePair<string, object?>("TraceId", activity.Id), state);
        });
        Assert.Equal(0, body.Position);
        Assert.Equal("response content", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvokeAsync_OnBodyLoggingExclusion_DoesNotBufferOrLogBodies(bool useEndpointMetadata)
    {
        // Arrange
        using var body = new MemoryStream(Encoding.UTF8.GetBytes("request-canary"));
        using var output = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;
        context.Response.Body = output;
        if (useEndpointMetadata)
        {
            context.SetEndpoint(new RouteEndpoint(next, RoutePatternFactory.Parse("/files"), 0,
                new EndpointMetadataCollection(typeof(StoredFileController).GetCustomAttributes(inherit: true)), "stored-file"));
            context.Request.ContentType = "application/json";
        }
        else
        {
            context.Request.ContentType = " \tMuLtIpArT/form-data; boundary=test";
        }
        Stream? downstreamBody = null;
        next(context).Returns(call =>
        {
            downstreamBody = call.Arg<HttpContext>().Response.Body;
            return call.Arg<HttpContext>().Response.WriteAsync("response-canary", CancellationToken.None);
        });

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Same(output, downstreamBody);
        Assert.Same(output, context.Response.Body);
        Assert.Equal("response-canary", Encoding.UTF8.GetString(output.ToArray()));
        Assert.Equal(0, body.Position);
        var messages = GetLogMessages(LogLevel.Debug).ToArray();
        Assert.Single(messages);
        Assert.DoesNotContain(messages, message => message.Contains("Request body:", StringComparison.Ordinal));
        Assert.DoesNotContain(messages, message => message.Contains("Response body:", StringComparison.Ordinal));
        await next.Received(1)(context);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvokeAsync_OnEndpointType_LogsRequestBodyOnlyForRouteEndpoint(bool routeEndpoint)
    {
        // Arrange
        using var body = new MemoryStream(Encoding.UTF8.GetBytes("request content"));
        using var output = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = body.Length;
        context.Request.ContentType = "text/plain";
        context.Response.Body = output;
        context.SetEndpoint(routeEndpoint
            ? new RouteEndpoint(next, RoutePatternFactory.Parse("/route"), 0, new EndpointMetadataCollection(), "route")
            : new Endpoint(null, new EndpointMetadataCollection(), "non-route"));
        Stream? downstreamBody = null;
        next(context).Returns(call =>
        {
            downstreamBody = call.Arg<HttpContext>().Response.Body;
            return call.Arg<HttpContext>().Response.WriteAsync("response content", CancellationToken.None);
        });

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var requestLogs = GetLogMessages(LogLevel.Debug)
            .Where(message => message.Contains("Request body:", StringComparison.Ordinal)).ToArray();
        Assert.Equal(routeEndpoint ? 1 : 0, requestLogs.Length);
        if (routeEndpoint)
            Assert.Contains("request content", Assert.Single(requestLogs));
        Assert.Contains("response content", GetBodyLog("Response body:"));
        Assert.NotSame(output, downstreamBody);
        Assert.Same(output, context.Response.Body);
        Assert.Equal("response content", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public async Task InvokeAsync_OnMissingOrZeroRequestLength_SkipsRequestBodyLog(long? length)
    {
        // Arrange
        using var body = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Request.Body = body;
        context.Request.ContentLength = length;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.DoesNotContain(GetLogMessages(LogLevel.Debug),
            message => message.Contains("Request body:", StringComparison.Ordinal));
        Assert.Equal(0, body.Position);
        await next.Received(1)(context);
    }

    [Theory]
    [InlineData("aUtHoRiZaTiOn")]
    [InlineData("Cookie")]
    [InlineData("Set-Cookie")]
    [InlineData("X-Api-Key")]
    [InlineData("X-Auth-Token")]
    public async Task InvokeAsync_OnSensitiveAndSafeHeaders_MasksOnlySensitiveValues(string sensitiveHeader)
    {
        // Arrange
        var context = new DefaultHttpContext();
        context.Request.Headers[sensitiveHeader] = "header-secret-canary";
        context.Request.Headers["X-Request-Id"] = "visible-id";

        // Act
        await sut.InvokeAsync(context);

        // Assert
        var message = GetBodyLog("Request headers:");
        Assert.Contains(sensitiveHeader + ": ***", message);
        Assert.DoesNotContain("header-secret-canary", message);
        Assert.Contains("X-Request-Id: visible-id", message);
        Assert.Equal("header-secret-canary", context.Request.Headers[sensitiveHeader].ToString());
        Assert.Empty(GetLogMessages(LogLevel.Information));
    }

    [Fact]
    public async Task InvokeAsync_OnEmptyResponse_SkipsResponseBodyLogAndRestoresStream()
    {
        // Arrange
        using var output = new MemoryStream();
        var context = new DefaultHttpContext();
        context.Response.Body = output;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Empty(output.ToArray());
        Assert.Same(output, context.Response.Body);
        Assert.DoesNotContain(GetLogMessages(LogLevel.Debug),
            message => message.Contains("Response body:", StringComparison.Ordinal));
        await next.Received(1)(context);
    }

    [Fact]
    public async Task InvokeAsync_OnHandledDownstreamError_LogsAndCopiesProblemInsteadOfPartialBody()
    {
        // Arrange
        var exception = new NotFoundException("Safe missing resource");
        var errorLogger = Substitute.For<ILogger<ExceptionHandlingMiddleware>>();
        loggerFactory.CreateLogger(typeof(ExceptionHandlingMiddleware).FullName!).Returns(errorLogger);
        logger.IsEnabled(LogLevel.Information).Returns(true);
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "handled-trace" };
        context.Response.Body = output;
        next(context).Returns(async call =>
        {
            var current = call.Arg<HttpContext>();
            current.Response.Headers["X-Partial"] = "discard";
            await current.Response.WriteAsync("partial-canary", CancellationToken.None);
            throw exception;
        });

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Same(output, context.Response.Body);
        Assert.Equal(404, context.Response.StatusCode);
        Assert.False(context.Response.Headers.ContainsKey("X-Partial"));
        var response = Encoding.UTF8.GetString(output.ToArray());
        using var problem = JsonDocument.Parse(response);
        Assert.Equal(404, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Safe missing resource", problem.RootElement.GetProperty("detail").GetString());
        Assert.Equal("handled-trace", problem.RootElement.GetProperty("traceId").GetString());
        Assert.DoesNotContain("partial-canary", response);
        Assert.Contains(response, GetBodyLog("Response body:"));
        Assert.Contains(GetLogMessages(LogLevel.Information), message => message.Contains("responded 404", StringComparison.Ordinal));
        var arguments = Assert.Single(errorLogger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .GetArguments();
        Assert.Same(exception, arguments[3]);
    }

    private IEnumerable<string> GetLogMessages(LogLevel level) => logger.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && Equals(call.GetArguments()[0], level))
        .Select(call => call.GetArguments()[2]!.ToString()!);

    private string GetBodyLog(string marker)
    {
        var log = Assert.Single(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log)
            && call.GetArguments()[0] is LogLevel.Debug
            && call.GetArguments()[2]?.ToString()?.Contains(marker, StringComparison.Ordinal) == true);
        return log.GetArguments()[2]!.ToString()!;
    }
}
