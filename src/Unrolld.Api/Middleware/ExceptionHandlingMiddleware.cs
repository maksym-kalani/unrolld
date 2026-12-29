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
        catch (Exception ex)
        {
            LogException(context, ex);
            if (context.Response.HasStarted)
                throw;

            await (ex switch
            {
                BadHttpRequestException request => WriteExceptionAsync(context, request.StatusCode),
                PasswordValidationException password => WriteExceptionAsync(context, StatusCodes.Status400BadRequest,
                    StringConstants.PasswordValidationFailed,
                    new Dictionary<string, string[]> { ["request"] = password.Errors.ToArray() }),
                AuthenticationException => WriteExceptionAsync(context, StatusCodes.Status401Unauthorized, ex.Message),
                AuthorizationException => WriteExceptionAsync(context, StatusCodes.Status403Forbidden, ex.Message),
                NotFoundException => WriteExceptionAsync(context, StatusCodes.Status404NotFound, ex.Message),
                ConflictException => WriteExceptionAsync(context, StatusCodes.Status409Conflict, ex.Message),
                BusinessValidationException => WriteExceptionAsync(context, StatusCodes.Status400BadRequest, ex.Message,
                    new Dictionary<string, string[]> { ["request"] = [ex.Message] }),
                DbUpdateConcurrencyException => WriteExceptionAsync(context, StatusCodes.Status409Conflict),
                DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UserNameIndex" or "EmailIndex" or "IX_Reviews_GameId_AuthorId" or "IX_GameTags_GameId_Value" or "PK_UserFavoriteGames" or "PK_UserWishlistGames" or "PK_UserFollows" or "IX_CampaignInvitations_Pending" } provider }
                    => WriteExceptionAsync(context, StatusCodes.Status409Conflict,
                        provider.ConstraintName switch
                        {
                            "UserNameIndex" => StringConstants.UsernameAlreadyInUse,
                            "EmailIndex" => StringConstants.EmailAlreadyInUse,
                            "IX_GameTags_GameId_Value" => StringConstants.GameTagAlreadyAssigned,
                            "PK_UserFavoriteGames" => StringConstants.FavoriteGameAlreadyAdded,
                            "PK_UserWishlistGames" => StringConstants.WishlistGameAlreadyAdded,
                            "PK_UserFollows" => StringConstants.UserAlreadyFollowed,
                            "IX_CampaignInvitations_Pending" => StringConstants.CampaignInvitationAlreadyPending,
                            _ => StringConstants.EditExistingReview,
                        }),
                _ => WriteExceptionAsync(context, StatusCodes.Status500InternalServerError, StringConstants.InternalError)
            });
        }
    }

    private void LogException(HttpContext context, Exception exception)
    {
        var traceId = GetTraceId(context);
        switch (exception)
        {
            case PasswordValidationException:
                logger.LogWarning(exception, "[{TraceId}] Password validation failed", traceId);
                break;
            case AuthenticationException:
                logger.LogWarning(exception, "[{TraceId}] Authentication failed", traceId);
                break;
            case AuthorizationException:
                logger.LogWarning(exception, "[{TraceId}] Access denied", traceId);
                break;
            case NotFoundException:
                logger.LogWarning(exception, "[{TraceId}] Resource not found", traceId);
                break;
            case ConflictException:
                logger.LogWarning(exception, "[{TraceId}] Conflict", traceId);
                break;
            case BusinessValidationException:
                logger.LogWarning(exception, "[{TraceId}] Validation failed", traceId);
                break;
            default:
                logger.LogError(exception, "[{TraceId}] Unhandled exception", traceId);
                break;
        }
    }

    private static Task WriteExceptionAsync(HttpContext context, int statusCode,
        string? detail = null, IDictionary<string, string[]>? errors = null)
    {
        context.Response.Clear();
        return ProblemDetailsHelper.WriteAsync(context, statusCode, detail, errors);
    }

    private static string GetTraceId(HttpContext context)
        => Activity.Current?.Id ?? context.TraceIdentifier;
}
