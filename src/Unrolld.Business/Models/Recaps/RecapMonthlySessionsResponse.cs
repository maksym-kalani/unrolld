namespace Unrolld.Business.Models.Recaps;

public sealed class RecapMonthlySessionsResponse
{
    public int Year { get; init; }
    public int Month { get; init; }
    public long SessionCount { get; init; }
}
