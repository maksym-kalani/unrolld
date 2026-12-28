using Unrolld.Data.Entities;

namespace Unrolld.Business.Models.Campaign;

internal sealed class CampaignSessionRow
{
    public required CampaignSession Session { get; init; }
    public string? MasterUserId { get; init; }
    public required CampaignSessionStatus Status { get; init; }
}
