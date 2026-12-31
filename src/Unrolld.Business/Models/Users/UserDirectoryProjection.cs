namespace Unrolld.Business.Models.Users;

public sealed class UserDirectoryProjection
{
    public long Id { get; init; }
    public string UserName { get; init; } = string.Empty;
    public long? ProfilePictureId { get; init; }
}
