namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignCharacterResponse
{
    public Guid Id { get; init; }
    public string UserId { get; init; } = default!;
    public string Name { get; init; } = default!;
    public bool IsActive { get; init; }
    public Guid? PictureId { get; init; }
}
