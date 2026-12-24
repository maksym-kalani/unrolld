using Microsoft.AspNetCore.Identity;

namespace Unrolld.Data.Entities;

public class AppUser : IdentityUser
{
    public DateTime CreatedAt { get; set; }
    public Guid? ProfilePictureId { get; set; }
    public DateTime? DeletedAt { get; set; }
    public bool IsDeleted => DeletedAt is not null;
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
    public ICollection<UserProfileLink> ProfileLinks { get; set; } = [];
    public ICollection<UserFavoriteGameSystem> FavoriteGameSystems { get; set; } = [];
    public ICollection<AppUserRole> UserRoles { get; set; } = [];
}
