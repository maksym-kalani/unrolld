namespace Unrolld.Business.Models.Campaign;

internal sealed class CampaignCurrentRow
{
    public required Data.Entities.Campaign Campaign { get; init; }
    public string? MasterUserId { get; init; }
    public required IReadOnlyList<string> UserIds { get; init; }
}
