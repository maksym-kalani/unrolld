namespace Unrolld.Data.Entities;

public sealed class UserFollow
{
    public string FollowerId { get; set; } = string.Empty;
    public string FollowedId { get; set; } = string.Empty;
}
