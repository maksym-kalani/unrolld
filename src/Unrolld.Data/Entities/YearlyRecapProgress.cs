namespace Unrolld.Data.Entities;

public sealed class YearlyRecapProgress
{
    public long Id { get; init; }
    public required int FirstIssueYear { get; init; }
    public required int NextIssueYear { get; set; }
}
