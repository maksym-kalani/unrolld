namespace Unrolld.Data.Entities;

public sealed class CampaignSkippedOccurrence
{
    public long CampaignId { get; init; }
    public DateOnly ScheduledOn { get; init; }
}
