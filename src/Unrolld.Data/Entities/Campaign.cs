namespace Unrolld.Data.Entities;

public sealed class Campaign
{
    public long Id { get; init; }
    public string Name { get; set; } = default!;
    public long GameId { get; init; }
    public long? PictureId { get; set; }
    public long CreatorUserId { get; init; }
    public bool IsOneshot { get; set; }
    public CampaignStatus Status { get; set; }
    public DateTime CreatedAt { get; init; }
    public DateOnly? TrackingStartDate { get; set; }
    public uint Version { get; set; }
    public ICollection<CampaignParticipant> Participants { get; } = [];
    public ICollection<CampaignMasterAssignment> MasterAssignments { get; } = [];
    public ICollection<CampaignCompletion> Completions { get; } = [];
    public ICollection<CampaignScheduleRevision> ScheduleRevisions { get; } = [];
}
