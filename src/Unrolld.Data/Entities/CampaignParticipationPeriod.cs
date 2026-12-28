namespace Unrolld.Data.Entities;

public sealed class CampaignParticipationPeriod
{
    public Guid Id { get; init; }
    public Guid ParticipantId { get; init; }
    public DateOnly StartedOn { get; init; }
    public DateTime StartedAt { get; init; }
    public required string StartedByUserId { get; init; }
    public CampaignHistoryCause StartCause { get; init; }
    public DateOnly? EndedOn { get; set; }
    public DateTime? EndedAt { get; set; }
    public string? EndedByUserId { get; set; }
    public CampaignHistoryCause? EndCause { get; set; }
}
