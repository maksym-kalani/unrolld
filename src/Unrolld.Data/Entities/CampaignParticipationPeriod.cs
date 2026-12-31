namespace Unrolld.Data.Entities;

public sealed class CampaignParticipationPeriod
{
    public long Id { get; init; }
    public long ParticipantId { get; init; }
    public DateOnly StartedOn { get; init; }
    public DateTime StartedAt { get; init; }
    public required long StartedByUserId { get; init; }
    public CampaignHistoryCause StartCause { get; init; }
    public DateOnly? EndedOn { get; set; }
    public DateTime? EndedAt { get; set; }
    public long? EndedByUserId { get; set; }
    public CampaignHistoryCause? EndCause { get; set; }
}
