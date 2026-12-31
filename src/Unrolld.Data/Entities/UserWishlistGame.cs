namespace Unrolld.Data.Entities;

public sealed class UserWishlistGame
{
    public long UserId { get; set; }
    public long GameId { get; set; }
    public DateTime AddedAt { get; set; }
    public Game Game { get; set; } = null!;
}
