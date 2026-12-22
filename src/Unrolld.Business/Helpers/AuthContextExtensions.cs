using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class AuthContextExtensions
{
    public static string GetUserIdOrThrow(this IAuthContext authContext) =>
        authContext.UserId
        ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);

    public static async Task<AppUser> GetActorAsync(this IAuthContext authContext,
        UserManager<AppUser> userManager, AppDbContext dbContext, CancellationToken ct = default)
    {
        var user = await userManager.FindByIdAsync(authContext.GetUserIdOrThrow())
            ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);
        if (authContext.SecurityStamp is null || authContext.SecurityStamp != user.SecurityStamp)
            throw new AuthenticationException(StringConstants.AuthenticationRequired);
        await EnsureEligibleAsync(user, userManager, dbContext, ct);
        return user;
    }

    public static async Task EnsureEligibleAsync(AppUser user, UserManager<AppUser> userManager,
        AppDbContext dbContext, CancellationToken ct = default)
    {
        if (!await IsRecoveryEligibleAsync(user, dbContext, ct) || await userManager.IsLockedOutAsync(user))
            throw new AuthenticationException(StringConstants.AuthenticationRequired);
    }

    public static async Task<bool> IsRecoveryEligibleAsync(AppUser user, AppDbContext dbContext,
        CancellationToken ct = default) =>
        !user.IsDeleted && !await dbContext.UserBans.ActiveForUser(user.Id, DateTime.UtcNow).AnyAsync(ct);

    public static void EnsureSucceeded(this IdentityResult result)
    {
        if (result.Succeeded)
            return;
        if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
            throw new DbUpdateConcurrencyException();
        if (result.Errors.Any(error => error.Code == "DuplicateUserName"))
            throw new ConflictException(StringConstants.UsernameAlreadyInUse);
        throw new BusinessValidationException(string.Join(", ", result.Errors.Select(error => error.Description)));
    }
}
