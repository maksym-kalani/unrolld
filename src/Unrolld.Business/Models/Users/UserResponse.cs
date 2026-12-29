namespace Unrolld.Business.Models.Users;

public class UserResponse
{
    public long Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public long? ProfilePictureId { get; set; }
}
