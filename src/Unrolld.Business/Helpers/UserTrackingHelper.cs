using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class UserTrackingHelper
{
    public static async Task<User> TrackForWriteAsync(AppDbContext context, string userId, CancellationToken ct)
    {
        var user = await context.Users.SingleOrDefaultAsync(candidate => candidate.Id == userId && candidate.DeletedAt == null, ct)
            ?? throw new NotFoundException(StringConstants.AccountNotFound);
        await TrackForWriteAsync(context, user, ct);
        return user;
    }

    public static Task TrackForWriteAsync(AppDbContext context, User user, CancellationToken ct)
    {
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        return context.SaveChangesAsync(ct);
    }
}
