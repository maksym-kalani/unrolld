namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignScheduleResponse
{
    public required IReadOnlyList<string> Weekdays { get; init; }
    public DateOnly TrackingStartDate { get; init; }
}
