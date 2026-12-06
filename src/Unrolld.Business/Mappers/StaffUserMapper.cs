using Unrolld.Business.Constants;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class StaffUserMapper
{
    public static StaffUserResponse ToStaffResponse(this AppUser entity, bool isBanned) => new()
    {
        Id = entity.IsDeleted ? null : entity.Id,
        UserName = entity.IsDeleted ? StringConstants.DeletedUser : entity.UserName ?? string.Empty,
        Email = entity.IsDeleted ? null : entity.Email ?? string.Empty,
        CreatedAt = entity.CreatedAt,
        Roles = entity.IsDeleted ? null : entity.UserRoles.Select(ur => ur.Role.Name!).ToList(),
        IsBanned = isBanned,
        IsDeleted = entity.IsDeleted,
    };
}
