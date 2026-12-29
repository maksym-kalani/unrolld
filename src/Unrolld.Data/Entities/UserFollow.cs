namespace Unrolld.Data.Entities;

public sealed class UserFollow
{
    public long FollowerId { get; set; }
    public long FollowedId { get; set; }
}
