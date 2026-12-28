namespace Unrolld.Data.Entities;

public sealed class CampaignMasterAssignment
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public string UserId { get; init; } = default!;
    public DateOnly StartedOn { get; init; }
    public DateTime StartedAt { get; init; }
    public DateOnly? EndedOn { get; set; }
    public DateTime? EndedAt { get; set; }
}
