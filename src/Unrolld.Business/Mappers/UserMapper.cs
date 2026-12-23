using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserMapper
{
    public static UserResponse ToDirectoryResponse(this UserDirectoryProjection projection) => new()
    {
        Id = projection.Id,
        UserName = projection.UserName,
        CreatedAt = projection.CreatedAt,
        ProfilePictureId = projection.ProfilePictureId,
        Roles = projection.Roles,
    };

    public static StaffUserResponse ToStaffResponse(this AppUser entity, bool isBanned) => new()
    {
        Id = entity.Id,
        UserName = entity.UserName ?? string.Empty,
        CreatedAt = entity.CreatedAt,
        Email = entity.IsDeleted ? null : entity.Email ?? string.Empty,
        Roles = entity.IsDeleted ? null : entity.UserRoles.Select(ur => ur.Role.Name!).ToList(),
        IsBanned = isBanned,
        IsDeleted = entity.IsDeleted,
    };
}
