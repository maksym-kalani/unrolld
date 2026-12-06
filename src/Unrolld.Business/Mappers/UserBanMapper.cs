using Unrolld.Business.Models.Bans;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserBanMapper
{
    public static UserBanResponse ToResponse(this UserBan entity) => new()
    {
        Id = entity.Id,
        UserId = entity.UserId ?? string.Empty,
        UserEmail = entity.User?.Email ?? "deleted user",
        BannedAt = entity.BannedAt,
        BannedUntil = entity.BannedUntil,
        Reason = entity.Reason,
        BannedByEmail = entity.BannedByUser?.Email ?? "deleted user",
        UnbannedAt = entity.UnbannedAt,
        UnbannedByEmail = entity.UnbannedAt is null ? null : entity.UnbannedByUser?.Email ?? "deleted user",
        UnbanReason = entity.UnbanReason,
        IsActive = entity.IsActive,
    };
}
