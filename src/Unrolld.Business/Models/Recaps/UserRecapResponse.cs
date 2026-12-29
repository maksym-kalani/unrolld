namespace Unrolld.Business.Models.Recaps;

public sealed class UserRecapResponse
{
    public long Id { get; init; }
    public int Year { get; init; }
    public DateOnly PeriodStartDate { get; init; }
    public DateOnly PeriodEndDateExclusive { get; init; }
    public DateTime GeneratedAt { get; init; }
    public required RecapMetricsResponse Metrics { get; init; }
}
