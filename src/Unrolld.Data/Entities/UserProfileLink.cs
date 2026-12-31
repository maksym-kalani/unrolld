namespace Unrolld.Data.Entities;

public class UserProfileLink
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string Label { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public long Position { get; set; }
    public User User { get; set; } = null!;
}
