using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserMapper
{
    public static UserResponse ToDirectoryResponse(this UserDirectoryProjection projection) => new()
    {
        Id = projection.Id,
        UserName = projection.UserName,
        ProfilePictureId = projection.ProfilePictureId,
    };

    public static UserProfileResponse ToProfileResponse(this AppUser entity) => new()
    {
        Id = entity.Id,
        UserName = entity.UserName ?? string.Empty,
        CreatedAt = entity.CreatedAt,
        Roles = entity.UserRoles.Select(role => role.Role.Name!).ToList(),
        ProfilePictureId = entity.ProfilePictureId,
        Links = entity.ProfileLinks.OrderBy(link => link.Position).Select(link => link.ToResponse()).ToList(),
        Favorites = entity.FavoriteGameSystems.Select(favorite => favorite.ToResponse()).ToList(),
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
        Links = entity.IsDeleted ? null : entity.ProfileLinks.OrderBy(link => link.Position)
            .Select(link => link.ToResponse()).ToList(),
    };

    public static UserFavoriteGameSystemResponse ToResponse(this UserFavoriteGameSystem entity) => new()
    {
        GameSystemId = entity.GameSystemId,
        Name = entity.GameSystem.Name,
        LogoId = entity.GameSystem.LogoId,
    };

    public static UserProfileLinkResponse ToResponse(this UserProfileLink entity) => new()
    {
        Label = entity.Label,
        Url = entity.Url,
    };
}
