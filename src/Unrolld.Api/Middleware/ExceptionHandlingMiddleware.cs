using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Unrolld.Api.Helpers;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;

namespace Unrolld.Middleware;

public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception) when (context.Response.HasStarted)
        {
            throw;
        }
        catch (BadHttpRequestException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Invalid HTTP request", GetTraceId(context));
            await WriteExceptionAsync(context, ex.StatusCode);
        }
        catch (PasswordValidationException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Password validation failed", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status400BadRequest,
                StringConstants.PasswordValidationFailed,
                new Dictionary<string, object?> { ["errors"] = ex.Errors });
        }
        catch (AuthenticationException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Authentication failed", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status401Unauthorized, ex.Message);
        }
        catch (AuthorizationException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Access denied", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status403Forbidden, ex.Message);
        }
        catch (NotFoundException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Resource not found", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status404NotFound, ex.Message);
        }
        catch (ConflictException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Conflict", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status409Conflict, ex.Message);
        }
        catch (BusinessValidationException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Validation failed", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status400BadRequest, ex.Message);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogWarning(ex, "[{TraceId}] Persistence conflict", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status409Conflict);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UserNameIndex" or "EmailIndex" } provider)
        {
            logger.LogWarning(ex, "[{TraceId}] Registration conflict", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status409Conflict,
                provider.ConstraintName == "UserNameIndex"
                    ? StringConstants.UsernameAlreadyInUse
                    : StringConstants.EmailAlreadyInUse);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[{TraceId}] Unhandled exception", GetTraceId(context));
            await WriteExceptionAsync(context, StatusCodes.Status500InternalServerError,
                StringConstants.InternalError);
        }
    }

    private static Task WriteExceptionAsync(HttpContext context, int statusCode,
        string? title = null, Dictionary<string, object?>? extras = null)
    {
        context.Response.Clear();
        return ProblemDetailsHelper.WriteAsync(context, statusCode, title, extras);
    }

    private static string GetTraceId(HttpContext context)
        => Activity.Current?.Id ?? context.TraceIdentifier;
}
