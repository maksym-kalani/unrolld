using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Middleware;

namespace Unrolld.Api.Tests.Middleware;

public class RequestLoggingMiddlewareTests
{
    private readonly ILogger<RequestLoggingMiddleware> _logger = Substitute.For<ILogger<RequestLoggingMiddleware>>();
    private readonly DefaultHttpContext _httpContext = new();
    private readonly RequestLoggingMiddleware _middleware;

    public RequestLoggingMiddlewareTests()
    {
        RequestDelegate next = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        };

        _logger.IsEnabled(LogLevel.Debug).Returns(true);
        _middleware = new RequestLoggingMiddleware(next, _logger);
        _httpContext.Response.Body = new MemoryStream();
    }

    [Fact]
    public async Task InvokeAsync_OnDownstreamFailure_RestoresResponseStream()
    {
        // Arrange
        var original = _httpContext.Response.Body;
        var middleware = new RequestLoggingMiddleware(_ => throw new InvalidOperationException("private-canary"), _logger);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(_httpContext));

        // Assert
        Assert.Same(original, _httpContext.Response.Body);
    }

    public static TheoryData<string, string> SensitiveFieldCases => new()
    {
        { "password", "Secret123!" },
        { "token", "eyJhbGciOi..." },
        { "secret", "my-secret-value" },
        { "apiKey", "ak_12345" },
        { "accessToken", "access-tok" },
        { "refreshToken", "refresh-tok" },
    };

    [Theory]
    [MemberData(nameof(SensitiveFieldCases))]
    public async Task InvokeAsync_OnSensitiveField_SanitizesValue(string fieldName, string fieldValue)
    {
        // Arrange
        var json = $@"{{""email"":""user@test.com"",""{fieldName}"":""{fieldValue}""}}";
        SetRequestBody(json);

        // Act
        await _middleware.InvokeAsync(_httpContext);

        // Assert
        var bodyLog = GetLoggedBody();
        Assert.NotNull(bodyLog);
        Assert.DoesNotContain(fieldValue, bodyLog);
        Assert.Contains("***", bodyLog);
    }

    [Fact]
    public async Task InvokeAsync_OnNonSensitiveField_PreservesValue()
    {
        // Arrange
        var json = @"{""email"":""user@test.com"",""name"":""John""}";
        SetRequestBody(json);

        // Act
        await _middleware.InvokeAsync(_httpContext);

        // Assert
        var bodyLog = GetLoggedBody();
        Assert.NotNull(bodyLog);
        Assert.Contains("user@test.com", bodyLog);
        Assert.Contains("John", bodyLog);
    }

    [Fact]
    public async Task InvokeAsync_OnSensitiveFieldCaseInsensitive_SanitizesValue()
    {
        // Arrange
        var json = @"{""Password"":""Secret123!""}";
        SetRequestBody(json);

        // Act
        await _middleware.InvokeAsync(_httpContext);

        // Assert
        var bodyLog = GetLoggedBody();
        Assert.NotNull(bodyLog);
        Assert.DoesNotContain("Secret123!", bodyLog);
        Assert.Contains("***", bodyLog);
    }

    [Fact]
    public async Task InvokeAsync_OnSensitiveResponseBody_SanitizesValue()
    {
        // Arrange
        var responseJson = @"{""accessToken"":""eyJhbGci..."",""refreshToken"":""O4LYZZ..."",""expiresAt"":""2026-04-22T21:38:47Z""}";
        RequestDelegate next = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            var bytes = Encoding.UTF8.GetBytes(responseJson);
            return ctx.Response.Body.WriteAsync(bytes, 0, bytes.Length, CancellationToken.None);
        };
        var middleware = new RequestLoggingMiddleware(next, _logger);

        // Act
        await middleware.InvokeAsync(_httpContext);

        // Assert
        var bodyLog = GetLoggedBody("Response body:");
        Assert.NotNull(bodyLog);
        Assert.DoesNotContain("eyJhbGci", bodyLog);
        Assert.DoesNotContain("O4LYZZ", bodyLog);
        Assert.Contains("expiresAt", bodyLog);
    }

    [Fact]
    public async Task InvokeAsync_OnLargeResponse_MasksLogsWithoutChangingContent()
    {
        // Arrange
        var json = "{\"name\":\"" + new string('a', 100_000) + "\",\"password\":\"secret-value\"}";
        var output = (MemoryStream)_httpContext.Response.Body;
        var middleware = new RequestLoggingMiddleware(
            ctx => ctx.Response.WriteAsync(json, CancellationToken.None), _logger);

        // Act
        await middleware.InvokeAsync(_httpContext);

        // Assert
        var bodyLog = GetLoggedBody("Response body:");
        Assert.NotNull(bodyLog);
        Assert.DoesNotContain("secret-value", bodyLog);
        Assert.Contains("***", bodyLog);
        Assert.Equal(json, Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public void MaskingRegex_OnConstruction_HasFiniteTimeout()
    {
        // Arrange
        var field = typeof(RequestLoggingMiddleware).GetField("SensitiveBodyFieldsPattern",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        // Act
        var regex = Assert.IsType<System.Text.RegularExpressions.Regex>(field?.GetValue(null));

        // Assert
        Assert.InRange(regex.MatchTimeout, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(1));
    }

    private void SetRequestBody(string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        _httpContext.Request.Body = new MemoryStream(bytes);
        _httpContext.Request.ContentLength = bytes.Length;
        _httpContext.Request.ContentType = "application/json";
    }

    private string? GetLoggedBody(string marker = "Request body:")
    {
        var calls = _logger.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ILogger.Log))
            .Where(c =>
            {
                var args = c.GetArguments();
                return args[0] is LogLevel.Debug
                       && args[2]?.ToString()?.Contains(marker) == true;
            })
            .ToList();

        return calls.FirstOrDefault()?.GetArguments()[2]?.ToString();
    }
}
