using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class AccountTrackingHelper
{
    public static async Task<User> TrackForWriteAsync(AppDbContext context, string accountId, CancellationToken ct)
    {
        var account = await context.Users.SingleOrDefaultAsync(user => user.Id == accountId && user.DeletedAt == null, ct)
            ?? throw new NotFoundException(StringConstants.AccountNotFound);
        account.ConcurrencyStamp = Guid.NewGuid().ToString();
        await context.SaveChangesAsync(ct);
        return account;
    }
}
