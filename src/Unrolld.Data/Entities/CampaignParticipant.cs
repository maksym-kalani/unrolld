namespace Unrolld.Data.Entities;

public sealed class CampaignParticipant
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public long UserId { get; init; }
    public ICollection<CampaignParticipationPeriod> Periods { get; } = [];
}
