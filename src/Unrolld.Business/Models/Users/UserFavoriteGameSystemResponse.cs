namespace Unrolld.Business.Models.Users;

public sealed class UserFavoriteGameSystemResponse
{
    public Guid GameSystemId { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? LogoId { get; set; }
}
