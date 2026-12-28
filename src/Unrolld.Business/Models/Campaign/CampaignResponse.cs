namespace Unrolld.Business.Models.Campaign;

public class CampaignResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = default!;
    public Guid GameId { get; set; }
    public bool IsOneshot { get; set; }
    public string Status { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
}
