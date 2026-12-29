namespace Unrolld.Data.Entities;

public sealed class UserRecap
{
    public long Id { get; init; }
    public required long UserId { get; init; }
    public required int Year { get; init; }
    public required DateOnly PeriodStartDate { get; init; }
    public required DateOnly PeriodEndDateExclusive { get; init; }
    public required DateTime GeneratedAt { get; init; }
    public required string Metrics { get; init; }
}
