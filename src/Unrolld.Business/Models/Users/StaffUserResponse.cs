namespace Unrolld.Business.Models.Users;

public class StaffUserResponse
{
    public string? Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public DateTime CreatedAt { get; set; }
    public IReadOnlyList<string>? Roles { get; set; }
    public bool IsBanned { get; set; }
    public bool IsDeleted { get; set; }
}
