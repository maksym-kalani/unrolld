namespace Unrolld.Business.Models.Recaps;

public sealed class RecapCalendarActivityResponse
{
    public IReadOnlyList<RecapMonthlySessionsResponse> MonthlySessions { get; init; } = [];
    public IReadOnlyList<RecapMonthResponse> MostActiveMonths { get; init; } = [];
    public long ActiveMonthCount { get; init; }
    public decimal AverageSessionsPerWeek { get; init; }
    public long LongestWeekStreak { get; init; }
}
