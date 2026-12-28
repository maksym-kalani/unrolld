using Unrolld.Data.Entities;

namespace Unrolld.Business.Extensions;

internal static class UserBanQueryExtensions
{
    public static IQueryable<UserBan> Active(this IQueryable<UserBan> query, DateTime utcNow) =>
        query.Where(b => b.UnbannedAt == null && (b.BannedUntil == null || b.BannedUntil > utcNow));

    public static IQueryable<UserBan> ActiveForUser(this IQueryable<UserBan> query, string userId, DateTime utcNow) =>
        query.Where(b => b.UserId == userId).Active(utcNow);
}
