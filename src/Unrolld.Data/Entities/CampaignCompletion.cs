namespace Unrolld.Data.Entities;

public sealed class CampaignCompletion
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public long ActorUserId { get; init; }
    public DateOnly CompletedOn { get; init; }
    public DateTime RecordedAt { get; init; }
    public CampaignStatus PreviousStatus { get; init; }
    public CampaignHistoryCause Cause { get; init; }
}
