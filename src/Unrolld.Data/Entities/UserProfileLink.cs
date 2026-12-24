namespace Unrolld.Data.Entities;

public class UserProfileLink
{
    public Guid Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public long Position { get; set; }
    public AppUser User { get; set; } = null!;
}
