using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class UserMapper
{
    public static UserResponse ToResponse(this AppUser entity) => new()
    {
        Id = entity.Id,
        UserName = entity.UserName ?? string.Empty,
        CreatedAt = entity.CreatedAt,
    };
}
