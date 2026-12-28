namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignSessionResponse
{
    public Guid Id { get; init; }
    public DateOnly? Date { get; init; }
    public string? MasterUserId { get; init; }
    public required string Status { get; init; }
}
