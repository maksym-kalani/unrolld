namespace Unrolld.Business.Models.Users;

public class UserResponse
{
    public string Id { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public Guid? ProfilePictureId { get; set; }
    public IReadOnlyList<string> Roles { get; set; } = [];
}
