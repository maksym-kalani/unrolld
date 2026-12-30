namespace Unrolld.Business.Models.Campaign;

internal sealed class CampaignCurrentRow
{
    public required Data.Entities.Campaign Campaign { get; init; }
    public long? GameLogoId { get; init; }
    public long? MasterUserId { get; init; }
    public required IReadOnlyList<long> UserIds { get; init; }
    public string[]? Weekdays { get; init; }
}
