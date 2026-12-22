using Unrolld.Business.Models.Bans;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserBanMapper
{
    public static UserBanResponse ToResponse(this UserBan entity) => new()
    {
        Id = entity.Id,
        UserId = entity.UserId ?? string.Empty,
        UserEmail = entity.User is { IsDeleted: true } ? string.Empty : entity.User?.Email ?? "deleted user",
        UserName = entity.User?.UserName,
        BannedByUserId = entity.BannedByUserId,
        BannedByUserName = entity.BannedByUser?.UserName,
        UnbannedByUserId = entity.UnbannedByUserId,
        UnbannedByUserName = entity.UnbannedByUser?.UserName,
        BannedAt = entity.BannedAt,
        BannedUntil = entity.BannedUntil,
        Reason = entity.Reason,
        BannedByEmail = entity.BannedByUser is { IsDeleted: true } ? string.Empty : entity.BannedByUser?.Email ?? "deleted user",
        UnbannedAt = entity.UnbannedAt,
        UnbannedByEmail = entity switch
        {
            { UnbannedAt: null } => null,
            { UnbannedByUser.IsDeleted: true } => string.Empty,
            _ => entity.UnbannedByUser?.Email ?? "deleted user"
        },
        UnbanReason = entity.UnbanReason,
        IsActive = entity.IsActive,
    };
}
