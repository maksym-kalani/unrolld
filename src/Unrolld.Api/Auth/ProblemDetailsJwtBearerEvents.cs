using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Api.Helpers;
using Unrolld.Business.Constants;
using Unrolld.Business.Extensions;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Api.Auth;

public class ProblemDetailsJwtBearerEvents(UserManager<User> userManager, AppDbContext dbContext,
    TimeProvider timeProvider) : JwtBearerEvents
{
    /// <inheritdoc />
    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal;
        var userId = principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        var stampInToken = principal?.FindFirstValue(StringConstants.SecurityStampClaim);

        if (!long.TryParse(userId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || id <= 0 || stampInToken is null)
        {
            context.Fail("Missing required claims.");
            return;
        }

        var user = await userManager.FindByIdAsync(id.ToString(CultureInfo.InvariantCulture));
        if (user is null || user.SecurityStamp != stampInToken)
        {
            context.Fail("Security stamp mismatch.");
            return;
        }

        if (user.IsDeleted || await dbContext.UserBans.ActiveForUser(id, timeProvider.GetUtcNow().UtcDateTime)
                .AnyAsync(context.HttpContext.RequestAborted))
            context.Fail("Account is not eligible.");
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
