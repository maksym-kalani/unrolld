namespace Unrolld.Business.Models.Campaign;

internal sealed class CampaignCharacterRow
{
    public required Data.Entities.CampaignCharacter Character { get; init; }
    public required string UserId { get; init; }
    public bool IsActive { get; init; }
}
