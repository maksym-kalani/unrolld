namespace Unrolld.Data.Entities;

public sealed class CampaignScheduleRevision
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public Campaign Campaign { get; init; } = default!;
    public DateOnly EffectiveOn { get; init; }
    public int Revision { get; init; }
    public required string[] Weekdays { get; init; }
}
