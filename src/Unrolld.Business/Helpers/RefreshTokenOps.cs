using Microsoft.EntityFrameworkCore;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class RefreshTokenOps
{
    public static async Task RevokeAllActiveAsync(AppDbContext dbContext, string userId, CancellationToken ct = default)
    {
        var activeTokens = await dbContext.RefreshTokens
            .Where(r => r.UserId == userId && r.RevokedAt == null && r.ExpiresAt > DateTime.UtcNow)
            .ToListAsync(ct);

        if (activeTokens.Count == 0)
            return;

        var now = DateTime.UtcNow;
        foreach (var token in activeTokens)
        {
            token.RevokedAt = now;
            token.RevokeReason = RevokeReason.SecurityRevocation;
        }

        await dbContext.SaveChangesAsync(ct);
    }
}
