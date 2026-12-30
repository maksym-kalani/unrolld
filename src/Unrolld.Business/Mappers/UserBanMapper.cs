using Unrolld.Business.Models.Bans;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserBanMapper
{
    public static UserBanResponse ToResponse(this UserBan entity, DateTime evaluationTime) => new()
    {
        Id = entity.Id,
        UserId = entity.UserId,
        UserName = entity.User.UserName ?? string.Empty,
        UserEmail = entity.User.IsDeleted ? string.Empty : entity.User.Email ?? string.Empty,
        BannedAt = entity.BannedAt,
        BannedUntil = entity.BannedUntil,
        Reason = entity.Reason,
        BannedByUserId = entity.BannedByUserId,
        BannedByUserName = entity.BannedByUser?.UserName,
        BannedByEmail = entity.BannedByUser is { IsDeleted: false } issuer ? issuer.Email : null,
        UnbannedAt = entity.UnbannedAt,
        UnbannedByUserId = entity.UnbannedByUserId,
        UnbannedByUserName = entity.UnbannedByUser?.UserName,
        UnbannedByEmail = entity.UnbannedByUser is { IsDeleted: false } lifter ? lifter.Email : null,
        UnbanReason = entity.UnbanReason,
        IsActive = entity.UnbannedAt is null && (entity.BannedUntil is null || entity.BannedUntil > evaluationTime),
    };
}
