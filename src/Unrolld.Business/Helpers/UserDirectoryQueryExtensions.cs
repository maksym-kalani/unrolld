using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class UserDirectoryQueryExtensions
{
    public static IQueryable<AppUser> VisibleDirectoryUsers(this AppDbContext context, DateTime now) =>
        context.Users.Where(user => user.DeletedAt == null
            && !context.UserBans.Active(now).Any(ban => ban.UserId == user.Id));
}
