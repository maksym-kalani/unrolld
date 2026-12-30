using Unrolld.Business.Models.Bans;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserBanMapper
{
    public static UserBanResponse ToResponse(this UserBan entity) => new()
    {
        Id = entity.Id,
        UserId = entity.UserId,
        UserEmail = entity.User.IsDeleted ? string.Empty : entity.User.Email ?? string.Empty,
        BannedAt = entity.BannedAt,
        BannedUntil = entity.BannedUntil,
        Reason = entity.Reason,
        BannedByEmail = entity.BannedByUser is { IsDeleted: false } issuer ? issuer.Email : null,
        UnbannedAt = entity.UnbannedAt,
        UnbannedByEmail = entity.UnbannedByUser is { IsDeleted: false } lifter ? lifter.Email : null,
        UnbanReason = entity.UnbanReason,
        IsActive = entity.IsActive,
    };
}
