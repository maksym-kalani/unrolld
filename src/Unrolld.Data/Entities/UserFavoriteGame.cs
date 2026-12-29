namespace Unrolld.Data.Entities;

public sealed class UserFavoriteGame
{
    public long UserId { get; set; }
    public long GameId { get; set; }
    public DateTime AddedAt { get; set; }
    public Game Game { get; set; } = null!;
}
