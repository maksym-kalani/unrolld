namespace Unrolld.Data.Entities;

public sealed class UserFavoriteGameSystem
{
    public string UserId { get; set; } = string.Empty;
    public Guid GameSystemId { get; set; }
    public DateTime AddedAt { get; set; }
    public GameSystem GameSystem { get; set; } = null!;
}
