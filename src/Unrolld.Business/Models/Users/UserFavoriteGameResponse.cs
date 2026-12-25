namespace Unrolld.Business.Models.Users;

public sealed class UserFavoriteGameResponse
{
    public Guid GameId { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? LogoId { get; set; }
}
