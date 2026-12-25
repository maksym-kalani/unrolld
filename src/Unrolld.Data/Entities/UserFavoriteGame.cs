namespace Unrolld.Data.Entities;

public sealed class UserFavoriteGame
{
    public string UserId { get; set; } = string.Empty;
    public Guid GameId { get; set; }
    public DateTime AddedAt { get; set; }
    public Game Game { get; set; } = null!;
}
