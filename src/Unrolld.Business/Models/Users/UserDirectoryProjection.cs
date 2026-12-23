namespace Unrolld.Business.Models.Users;

public sealed class UserDirectoryProjection
{
    public string Id { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public Guid? ProfilePictureId { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
}
