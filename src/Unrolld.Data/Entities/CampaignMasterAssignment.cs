namespace Unrolld.Data.Entities;

public sealed class CampaignMasterAssignment
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public string UserId { get; init; } = default!;
    public DateOnly StartedOn { get; init; }
    public DateTime StartedAt { get; init; }
    public required string StartedByUserId { get; init; }
    public CampaignHistoryCause StartCause { get; init; }
    public Guid? PreviousAssignmentId { get; init; }
    public CampaignMasterAssignment? PreviousAssignment { get; init; }
    public DateOnly? EndedOn { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? EndedByUserId { get; set; }
}
