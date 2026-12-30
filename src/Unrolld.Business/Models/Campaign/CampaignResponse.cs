namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignResponse
{
    public long Id { get; set; }
    public string Name { get; set; } = default!;
    public long GameId { get; set; }
    public long? GameLogoId { get; init; }
    public long? PictureId { get; init; }
    public bool IsOneshot { get; set; }
    public string Status { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
    public required long CreatorUserId { get; init; }
    public long? MasterUserId { get; init; }
    public required IReadOnlyList<long> UserIds { get; init; }
    public CampaignScheduleResponse? Schedule { get; init; }
}
