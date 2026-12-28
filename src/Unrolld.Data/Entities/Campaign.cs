namespace Unrolld.Data.Entities;

public sealed class Campaign
{
    public Guid Id { get; init; }
    public string Name { get; set; } = default!;
    public Guid GameId { get; init; }
    public string CreatorUserId { get; init; } = default!;
    public bool IsOneshot { get; set; }
    public CampaignStatus Status { get; set; }
    public DateTime CreatedAt { get; init; }
    public uint Version { get; set; }
    public ICollection<CampaignParticipant> Participants { get; } = [];
    public ICollection<CampaignMasterAssignment> MasterAssignments { get; } = [];
    public ICollection<CampaignCompletion> Completions { get; } = [];
}
