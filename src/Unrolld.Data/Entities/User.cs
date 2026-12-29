using Microsoft.AspNetCore.Identity;

namespace Unrolld.Data.Entities;

public class User : IdentityUser<long>
{
    public DateTime CreatedAt { get; set; }
    public long? ProfilePictureId { get; set; }
    public DateTime? DeletedAt { get; set; }
    public bool IsDeleted => DeletedAt is not null;
    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
    public ICollection<UserProfileLink> ProfileLinks { get; set; } = [];
    public ICollection<UserFavoriteGame> FavoriteGames { get; set; } = [];
    public ICollection<UserWishlistGame> WishlistGames { get; set; } = [];
    public ICollection<AppUserRole> UserRoles { get; set; } = [];
}
