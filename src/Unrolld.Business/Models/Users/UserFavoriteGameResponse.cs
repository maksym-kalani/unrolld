namespace Unrolld.Business.Models.Users;

public sealed class UserFavoriteGameResponse
{
    public long GameId { get; set; }
    public string Name { get; set; } = string.Empty;
    public long? LogoId { get; set; }
}
