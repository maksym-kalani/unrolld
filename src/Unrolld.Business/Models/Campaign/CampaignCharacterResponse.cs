namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignCharacterResponse
{
    public long Id { get; init; }
    public long UserId { get; init; }
    public string Name { get; init; } = default!;
    public bool IsActive { get; init; }
    public long? PictureId { get; init; }
}
