using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Middleware;

namespace Unrolld.Api.Tests.Middleware;

public sealed class ExceptionHandlingMiddlewareTests
{
    public static TheoryData<Exception, int, string, LogLevel, string> ErrorCases => new()
    {
        { new PasswordValidationException(["Too short"]), 400, StringConstants.PasswordValidationFailed, LogLevel.Warning, "Password validation failed" },
        { new AuthenticationException("Bad credentials"), 401, "Bad credentials", LogLevel.Warning, "Authentication failed" },
        { new AuthorizationException("Forbidden"), 403, "Forbidden", LogLevel.Warning, "Access denied" },
        { new NotFoundException("Not found"), 404, "Not found", LogLevel.Warning, "Resource not found" },
        { new ConflictException("Conflict"), 409, "Conflict", LogLevel.Warning, "Conflict" },
        { new BusinessValidationException("Invalid"), 400, "Invalid", LogLevel.Warning, "Validation failed" },
        { new BadHttpRequestException("private-canary", 413), 413, "Payload Too Large", LogLevel.Error, "Unhandled exception" },
        { new DbUpdateConcurrencyException("private-canary"), 409, "Conflict", LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("UserNameIndex"), 409, StringConstants.UsernameAlreadyInUse, LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("EmailIndex"), 409, StringConstants.EmailAlreadyInUse, LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("IX_Reviews_GameId_AuthorId"), 409, StringConstants.EditExistingReview, LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("IX_GameTags_GameId_Value"), 409, StringConstants.GameTagAlreadyAssigned, LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("PK_UserFavoriteGames"), 409, StringConstants.FavoriteGameAlreadyAdded, LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("PK_UserWishlistGames"), 409, StringConstants.WishlistGameAlreadyAdded, LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("PK_UserFollows"), 409, StringConstants.UserAlreadyFollowed, LogLevel.Error, "Unhandled exception" },
        { UniqueViolation("UnrelatedIndex"), 500, StringConstants.InternalError, LogLevel.Error, "Unhandled exception" },
        { new DbUpdateException("private-canary", new PostgresException("private-canary", "ERROR", "ERROR",
            PostgresErrorCodes.ForeignKeyViolation, constraintName: "UserNameIndex")),
            500, StringConstants.InternalError, LogLevel.Error, "Unhandled exception" },
        { new DbUpdateException("private-canary"), 500, StringConstants.InternalError, LogLevel.Error, "Unhandled exception" },
        { new InvalidOperationException("private-canary"), 500, StringConstants.InternalError, LogLevel.Error, "Unhandled exception" },
    };

    [Theory]
    [MemberData(nameof(ErrorCases))]
    public async Task InvokeAsync_OnException_WritesSafeProblemAndLogsOriginalException(
        Exception exception, int status, string title, LogLevel level, string message)
    {
        // Arrange
        var logger = Substitute.For<ILogger<ExceptionHandlingMiddleware>>();
        var next = Substitute.For<RequestDelegate>();
        next(Arg.Any<HttpContext>()).Returns(Task.FromException(exception));
        var sut = new ExceptionHandlingMiddleware(next, logger);
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "error-trace" };
        context.Response.Body = output;
        context.Response.Headers["X-Partial"] = "discard";
        await context.Response.WriteAsync("discard", CancellationToken.None);

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        Assert.False(context.Response.Headers.ContainsKey("X-Partial"));
        Assert.Equal(status == 401 ? "Bearer" : string.Empty, context.Response.Headers.WWWAuthenticate.ToString());
        using var problem = JsonDocument.Parse(output.ToArray());
        Assert.Equal(status, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(status),
            problem.RootElement.GetProperty("title").GetString());
        Assert.Equal("/", problem.RootElement.GetProperty("instance").GetString());
        if (exception is not BadHttpRequestException and not DbUpdateConcurrencyException)
            Assert.Equal(title, problem.RootElement.GetProperty("detail").GetString());
        IEnumerable<string>? expectedErrors = exception switch
        {
            PasswordValidationException password => password.Errors,
            BusinessValidationException validation => [validation.Message],
            _ => null
        };
        if (expectedErrors is not null)
        {
            var errors = problem.RootElement.GetProperty("errors");
            Assert.Equal(JsonValueKind.Object, errors.ValueKind);
            Assert.Equal(expectedErrors, errors.GetProperty("request").EnumerateArray().Select(error => error.GetString()));
        }
        Assert.Equal("error-trace", problem.RootElement.GetProperty("traceId").GetString());
        Assert.DoesNotContain("private-canary", problem.RootElement.GetRawText());
        var arguments = Assert.Single(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .GetArguments();
        Assert.Equal(level, arguments[0]);
        Assert.Same(exception, arguments[3]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        Assert.Equal(new KeyValuePair<string, object?>[]
        {
            new("TraceId", "error-trace"),
            new("{OriginalFormat}", "[{TraceId}] " + message),
        }, state);
    }

    [Fact]
    public async Task InvokeAsync_OnStartedResponse_RethrowsWithoutChangingResponse()
    {
        // Arrange
        var exception = new InvalidOperationException("Unexpected");
        var next = Substitute.For<RequestDelegate>();
        next(Arg.Any<HttpContext>()).Returns(Task.FromException(exception));
        var sut = new ExceptionHandlingMiddleware(next, Substitute.For<ILogger<ExceptionHandlingMiddleware>>());
        var context = new DefaultHttpContext();
        var feature = Substitute.For<IHttpResponseFeature>();
        feature.HasStarted.Returns(true);
        feature.StatusCode = StatusCodes.Status202Accepted;
        feature.Headers = new HeaderDictionary { ["X-Existing"] = "preserved" };
        context.Features.Set(feature);
        using var output = new MemoryStream([1, 2, 3]);
        context.Response.Body = output;

        // Act
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.InvokeAsync(context));

        // Assert
        Assert.Same(exception, error);
        Assert.Equal(StatusCodes.Status202Accepted, context.Response.StatusCode);
        Assert.Equal("preserved", context.Response.Headers["X-Existing"]);
        Assert.Equal(new byte[] { 1, 2, 3 }, output.ToArray());
        Assert.Same(output, context.Response.Body);
    }

    [Fact]
    public async Task InvokeAsync_OnSuccess_DoesNotModifyResponse()
    {
        // Arrange
        var next = Substitute.For<RequestDelegate>();
        next(Arg.Any<HttpContext>()).Returns(Task.CompletedTask);
        var sut = new ExceptionHandlingMiddleware(next, Substitute.For<ILogger<ExceptionHandlingMiddleware>>());
        var context = new DefaultHttpContext();
        context.Response.StatusCode = StatusCodes.Status204NoContent;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_OnCurrentActivity_UsesActivityTraceAndPreservesFullExceptionDiagnostics()
    {
        // Arrange
        using var activity = new Activity("unit-exception").Start();
        var exception = new InvalidOperationException("diagnostic-canary", new IOException("inner-canary"));
        var logger = Substitute.For<ILogger<ExceptionHandlingMiddleware>>();
        var next = Substitute.For<RequestDelegate>();
        next(Arg.Any<HttpContext>()).Returns(async _ =>
        {
            await Task.Yield();
            throw exception;
        });
        var sut = new ExceptionHandlingMiddleware(next, logger);
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "fallback-trace" };
        context.Response.Body = output;

        // Act
        await sut.InvokeAsync(context);

        // Assert
        using var problem = JsonDocument.Parse(output.ToArray());
        Assert.Equal(activity.Id, problem.RootElement.GetProperty("traceId").GetString());
        Assert.Equal(500, context.Response.StatusCode);
        Assert.DoesNotContain("diagnostic-canary", problem.RootElement.GetRawText());
        var arguments = Assert.Single(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .GetArguments();
        Assert.Same(exception, arguments[3]);
        Assert.NotEmpty(exception.StackTrace!);
        Assert.Contains("inner-canary", exception.ToString());
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        Assert.Contains(new KeyValuePair<string, object?>("TraceId", activity.Id), state);
        Assert.Equal(LogLevel.Error, arguments[0]);
    }

    private static DbUpdateException UniqueViolation(string index) => new("private-canary",
        new PostgresException("private-canary", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation, constraintName: index));
}
