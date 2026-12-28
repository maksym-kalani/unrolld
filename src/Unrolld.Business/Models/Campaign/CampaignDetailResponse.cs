namespace Unrolld.Business.Models.Campaign;

public sealed class CampaignDetailResponse : CampaignResponse
{
    public bool IsGameAvailable { get; init; }
    public required string CreatorUserId { get; init; }
    public string? MasterUserId { get; init; }
    public IReadOnlyList<CampaignParticipantResponse> Participants { get; init; } = [];
    public IReadOnlyList<CampaignMasterAssignmentResponse> MasterAssignments { get; init; } = [];
    public IReadOnlyList<CampaignCompletionResponse> Completions { get; init; } = [];
}
