namespace Unrolld.Business.Models.Users;

public sealed class UserDirectoryProjection
{
    public string Id { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public Guid? ProfilePictureId { get; init; }
}
