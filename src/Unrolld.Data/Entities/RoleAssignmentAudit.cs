namespace Unrolld.Data.Entities;

public sealed class RoleAssignmentAudit
{
    public long Id { get; init; }
    public required long ActorUserId { get; init; }
    public required long TargetUserId { get; init; }
    public required string Role { get; init; }
    public DateTime AssignedAt { get; init; }
}
