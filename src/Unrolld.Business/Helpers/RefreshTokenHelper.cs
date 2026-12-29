using Microsoft.EntityFrameworkCore;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class RefreshTokenHelper
{
    public static Task RevokeAllActiveAsync(AppDbContext dbContext, long userId, CancellationToken ct = default) =>
        RevokeAllActiveAsync(dbContext, userId, DateTime.UtcNow, ct);

    public static async Task RevokeAllActiveAsync(AppDbContext dbContext, long userId, DateTime now, CancellationToken ct)
    {
        var activeTokens = await dbContext.RefreshTokens
            .Where(r => r.UserId == userId && r.RevokedAt == null && r.ExpiresAt > now)
            .ToListAsync(ct);

        if (activeTokens.Count == 0)
            return;

        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
            token.RevokeReason = RevokeReason.SecurityRevocation;
        }

        await dbContext.SaveChangesAsync(ct);
    }
}
