using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class UserTrackingHelper
{
    public static async Task<User> TrackForWriteAsync(AppDbContext context, long userId, CancellationToken ct)
    {
        var user = await context.Users.SingleOrDefaultAsync(candidate => candidate.Id == userId && candidate.DeletedAt == null, ct)
            ?? throw new NotFoundException(StringConstants.AccountNotFound);
        await TrackForWriteAsync(context, user, ct);
        return user;
    }

    public static async Task TrackForWriteAsync(AppDbContext context, IEnumerable<long> userIds, User? actor,
        CancellationToken ct)
    {
        var accounts = actor is null ? userIds : userIds.Append(actor.Id);
        foreach (var id in accounts.Distinct().Order())
        {
            if (actor is not null && actor.Id == id)
                await TrackForWriteAsync(context, actor, ct);
            else
                await TrackForWriteAsync(context, id, ct);
        }
    }

    public static Task TrackForWriteAsync(AppDbContext context, User user, CancellationToken ct)
    {
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        return context.SaveChangesAsync(ct);
    }
}
