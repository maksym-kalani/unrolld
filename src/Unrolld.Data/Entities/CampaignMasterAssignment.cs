namespace Unrolld.Data.Entities;

public sealed class CampaignMasterAssignment
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public long UserId { get; init; }
    public DateOnly StartedOn { get; init; }
    public DateTime StartedAt { get; init; }
    public required long StartedByUserId { get; init; }
    public CampaignHistoryCause StartCause { get; init; }
    public long? PreviousAssignmentId { get; init; }
    public CampaignMasterAssignment? PreviousAssignment { get; init; }
    public DateOnly? EndedOn { get; set; }
    public DateTime? EndedAt { get; set; }
    public long? EndedByUserId { get; set; }
}
