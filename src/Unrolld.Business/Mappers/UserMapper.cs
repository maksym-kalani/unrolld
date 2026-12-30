using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserMapper
{
    public static User ToEntity(this RegisterRequest request) => new()
    {
        UserName = request.UserName,
        Email = request.Email,
        CreatedAt = DateTime.UtcNow,
    };

    public static UserResponse ToDirectoryResponse(this UserDirectoryProjection projection) => new()
    {
        Id = projection.Id,
        UserName = projection.UserName,
        ProfilePictureId = projection.ProfilePictureId,
    };

    public static UserProfileResponse ToProfileResponse(this User entity, bool isFollowing) => new()
    {
        Id = entity.Id,
        UserName = entity.UserName ?? string.Empty,
        CreatedAt = entity.CreatedAt,
        Roles = entity.UserRoles.Select(role => role.Role.Name!).ToList(),
        ProfilePictureId = entity.ProfilePictureId,
        Links = entity.ProfileLinks.OrderBy(link => link.Position).Select(link => link.ToResponse()).ToList(),
        Favorites = entity.FavoriteGames.Select(favorite => favorite.ToResponse()).ToList(),
        Wishlist = entity.WishlistGames.Select(selection => selection.ToResponse()).ToList(),
        IsFollowing = isFollowing,
    };

    public static StaffUserResponse ToStaffResponse(this User entity, bool isBanned) => new()
    {
        Id = entity.Id,
        UserName = entity.UserName ?? string.Empty,
        CreatedAt = entity.CreatedAt,
        Email = entity.IsDeleted ? null : entity.Email ?? string.Empty,
        Roles = entity.IsDeleted ? null : entity.UserRoles.Select(ur => ur.Role.Name!).ToList(),
        ProfilePictureId = entity.IsDeleted || isBanned ? null : entity.ProfilePictureId,
        IsBanned = isBanned,
        IsDeleted = entity.IsDeleted,
        Links = entity.IsDeleted ? null : entity.ProfileLinks.OrderBy(link => link.Position)
            .Select(link => link.ToResponse()).ToList(),
    };

    public static UserFavoriteGameResponse ToResponse(this UserFavoriteGame entity) => new()
    {
        GameId = entity.GameId,
        Name = entity.Game.Name,
        LogoId = entity.Game.LogoId,
    };

    public static UserWishlistGameResponse ToResponse(this UserWishlistGame entity) => new()
    {
        GameId = entity.GameId,
        Name = entity.Game.Name,
        LogoId = entity.Game.LogoId,
    };

    public static UserProfileLinkResponse ToResponse(this UserProfileLink entity) => new()
    {
        Label = entity.Label,
        Url = entity.Url,
    };
}
