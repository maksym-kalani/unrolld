namespace Unrolld.Business.Models.Users;

public sealed class UserProfileResponse
{
    public long Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public IReadOnlyList<string> Roles { get; set; } = [];
    public long? ProfilePictureId { get; set; }
    public IReadOnlyList<UserProfileLinkResponse> Links { get; set; } = [];
    public IReadOnlyList<UserFavoriteGameResponse> Favorites { get; set; } = [];
    public IReadOnlyList<UserWishlistGameResponse> Wishlist { get; set; } = [];
    public bool IsFollowing { get; set; }
}
