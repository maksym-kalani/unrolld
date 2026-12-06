using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Api.Errors;
using Unrolld.Business.Constants;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Api.Auth;

public class ProblemDetailsJwtBearerEvents(UserManager<AppUser> userManager, AppDbContext dbContext) : JwtBearerEvents
{
    /// <inheritdoc />
    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal;
        var userId = principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        var stampInToken = principal?.FindFirstValue(StringConstants.SecurityStampClaim);

        if (string.IsNullOrEmpty(userId) || stampInToken is null)
        {
            context.Fail("Missing required claims.");
            return;
        }

        var user = await userManager.FindByIdAsync(userId);
        var now = DateTime.UtcNow;
        if (user is null || user.DeletedAt is not null || user.SecurityStamp != stampInToken
            || await dbContext.UserBans.AnyAsync(b => b.UserId == userId && b.UnbannedAt == null
                && (b.BannedUntil == null || b.BannedUntil > now), context.HttpContext.RequestAborted))
        {
            context.Fail("Security stamp mismatch.");
        }
    }

    /// <inheritdoc />
    public override async Task Challenge(JwtBearerChallengeContext context)
    {
        context.HandleResponse();
        context.Response.Headers.WWWAuthenticate = "Bearer";
        await ProblemDetailsHelper.WriteAsync(context.HttpContext,
            StatusCodes.Status401Unauthorized, StringConstants.AuthenticationRequired);
    }

    /// <inheritdoc />
    public override async Task Forbidden(ForbiddenContext context)
    {
        await ProblemDetailsHelper.WriteAsync(context.HttpContext,
            StatusCodes.Status403Forbidden, StringConstants.InsufficientPermissions);
    }
}
