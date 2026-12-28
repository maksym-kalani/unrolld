namespace Unrolld.Data.Entities;

public sealed class CampaignSession
{
    public Guid Id { get; init; }
    public Guid CampaignId { get; init; }
    public DateOnly? Date { get; set; }
    public bool IsNotHeld { get; set; }
}
