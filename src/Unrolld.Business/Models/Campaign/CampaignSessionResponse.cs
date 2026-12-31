namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignSessionResponse
{
    public long Id { get; init; }
    public DateOnly? Date { get; init; }
    public long? MasterUserId { get; init; }
    public required string Status { get; init; }
    public bool IsExplicitlyCancelled { get; init; }
    public IReadOnlyList<long> AttendedUserIds { get; init; } = [];
    public IReadOnlyList<long> AbsentUserIds { get; init; } = [];
}
