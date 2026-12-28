namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = default!;
    public Guid GameId { get; set; }
    public bool IsOneshot { get; set; }
    public string Status { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
    public required string CreatorUserId { get; init; }
    public string? MasterUserId { get; init; }
    public required IReadOnlyList<string> UserIds { get; init; }
}
