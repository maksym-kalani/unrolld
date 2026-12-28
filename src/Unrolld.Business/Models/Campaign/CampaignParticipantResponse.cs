namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignParticipantResponse
{
    public Guid Id { get; init; }
    public required string UserId { get; init; }
    public IReadOnlyList<CampaignParticipationPeriodResponse> Periods { get; init; } = [];
}
