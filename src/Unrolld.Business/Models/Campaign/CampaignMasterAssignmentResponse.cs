namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignMasterAssignmentResponse
{
    public Guid Id { get; init; }
    public required string UserId { get; init; }
    public DateOnly StartedOn { get; init; }
    public DateTime StartedAt { get; init; }
    public DateOnly? EndedOn { get; init; }
    public DateTime? EndedAt { get; init; }
}
