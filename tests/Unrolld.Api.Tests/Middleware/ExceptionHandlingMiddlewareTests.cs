using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Unrolld.Business.Exceptions;
using Unrolld.Middleware;
using AuthenticationException = Unrolld.Business.Exceptions.AuthenticationException;

namespace Unrolld.Api.Tests.Middleware;

public class ExceptionHandlingMiddlewareTests
{
    private readonly ExceptionHandlingMiddleware _middleware;
    private readonly DefaultHttpContext _httpContext = new();
    private Exception? _exceptionToThrow;

    public ExceptionHandlingMiddlewareTests()
    {
        RequestDelegate next = _ => _exceptionToThrow is not null
            ? throw _exceptionToThrow
            : Task.CompletedTask;

        _middleware = new ExceptionHandlingMiddleware(next, NullLogger<ExceptionHandlingMiddleware>.Instance);
        _httpContext.Response.Body = new MemoryStream();
    }

    public static TheoryData<Exception, int> ExceptionStatusCodeCases => new()
    {
        { new PasswordValidationException(["Too short"]), StatusCodes.Status400BadRequest },
        { new AuthenticationException("Bad creds"), StatusCodes.Status401Unauthorized },
        { new AuthorizationException("Forbidden"), StatusCodes.Status403Forbidden },
        { new NotFoundException("Not found"), StatusCodes.Status404NotFound },
        { new ConflictException("Conflict"), StatusCodes.Status409Conflict },
        { new BusinessValidationException("Invalid"), StatusCodes.Status400BadRequest },
        { new InvalidOperationException("Unexpected"), StatusCodes.Status500InternalServerError },
    };

    [Theory]
    [MemberData(nameof(ExceptionStatusCodeCases))]
    public async Task InvokeAsync_OnException_ReturnsExpectedStatusCode(Exception exception, int expectedStatusCode)
    {
        // Arrange
        _exceptionToThrow = exception;

        // Act
        await _middleware.InvokeAsync(_httpContext);

        // Assert
        Assert.Equal(expectedStatusCode, _httpContext.Response.StatusCode);
        Assert.StartsWith("application/problem+json", _httpContext.Response.ContentType);
    }

    [Fact]
    public async Task InvokeAsync_OnStartedResponse_RethrowsOriginalException()
    {
        // Arrange
        var exception = new InvalidOperationException("private-canary");
        _exceptionToThrow = exception;
        var feature = Substitute.For<IHttpResponseFeature>();
        feature.HasStarted.Returns(true);
        _httpContext.Features.Set(feature);

        // Act
        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => _middleware.InvokeAsync(_httpContext));

        // Assert
        Assert.Same(exception, actual);
    }

    [Theory]
    [InlineData(LogLevel.Warning, "[{TraceId}] Conflict")]
    [InlineData(LogLevel.Error, "[{TraceId}] Unhandled exception")]
    public async Task InvokeAsync_OnException_LogsStructuredMessageAndSameException(LogLevel level, string template)
    {
        // Arrange
        Exception exception = level == LogLevel.Warning
            ? new ConflictException("Conflict")
            : new InvalidOperationException("Unexpected");
        var logger = Substitute.For<ILogger<ExceptionHandlingMiddleware>>();
        logger.IsEnabled(level).Returns(true);
        var middleware = new ExceptionHandlingMiddleware(_ => throw exception, logger);
        _httpContext.TraceIdentifier = "logging-trace";

        // Act
        await middleware.InvokeAsync(_httpContext);

        // Assert
        var call = Assert.Single(logger.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ILogger.Log));
        var arguments = call.GetArguments();
        Assert.Equal(level, arguments[0]);
        Assert.Same(exception, arguments[3]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        KeyValuePair<string, object?>[] expectedState =
        [
            new("TraceId", "logging-trace"),
            new("{OriginalFormat}", template),
        ];
        Assert.Equal(expectedState, state);
    }

    [Fact]
    public async Task InvokeAsync_OnSuccess_DoesNotModifyResponse()
    {
        // Arrange
        _exceptionToThrow = null;

        // Act
        await _middleware.InvokeAsync(_httpContext);

        // Assert
        Assert.Equal(StatusCodes.Status200OK, _httpContext.Response.StatusCode);
    }
}
