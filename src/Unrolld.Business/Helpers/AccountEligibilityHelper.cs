using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class AccountEligibilityHelper
{
    public static async Task<User> LoadAsync(AppDbContext context, string userId, string securityStamp,
        DateTime now, CancellationToken ct)
    {
        var user = await context.Users.Include(candidate => candidate.UserRoles).ThenInclude(role => role.Role)
            .SingleOrDefaultAsync(candidate => candidate.Id == userId && candidate.DeletedAt == null, ct);
        if (user is null || user.SecurityStamp != securityStamp)
            throw new AuthenticationException(StringConstants.AuthenticationRequired);
        if (!user.UserRoles.Any(role => role.Role.Name is AppRoles.User or AppRoles.Moderator or AppRoles.Admin)
            || await context.UserBans.Active(now).AnyAsync(ban => ban.UserId == userId, ct))
            throw new AuthorizationException(StringConstants.InsufficientPermissions);

        return user;
    }
}
