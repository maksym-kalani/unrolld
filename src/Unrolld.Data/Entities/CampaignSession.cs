namespace Unrolld.Data.Entities;

public sealed class CampaignSession
{
    public long Id { get; init; }
    public long CampaignId { get; init; }
    public Campaign Campaign { get; init; } = default!;
    public DateOnly? Date { get; set; }
    public DateOnly? ScheduledOn { get; set; }
    public bool IsDateCorrected { get; set; }
    public bool IsNotHeld { get; set; }
    public ICollection<CampaignSessionAbsence> Absences { get; } = [];
}
