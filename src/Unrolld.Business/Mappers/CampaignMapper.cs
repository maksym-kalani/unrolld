using Unrolld.Business.Models.Campaign;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class CampaignMapper
{
    public static CampaignResponse ToResponse(this Campaign campaign) => Map(campaign, new CampaignResponse());

    public static CampaignDetailResponse ToDetailResponse(this Campaign campaign, bool isGameAvailable) =>
        Map(campaign, new CampaignDetailResponse
        {
            IsGameAvailable = isGameAvailable,
            CreatorUserId = campaign.CreatorUserId,
            MasterUserId = campaign.MasterAssignments.SingleOrDefault(assignment => assignment.EndedAt is null)?.UserId,
            Participants = campaign.Participants.OrderBy(participant => participant.Id)
                .Select(participant => new CampaignParticipantResponse
                {
                    Id = participant.Id,
                    UserId = participant.UserId,
                    Periods = participant.Periods.OrderBy(period => period.StartedOn)
                        .ThenBy(period => period.StartedAt).ThenBy(period => period.Id)
                        .Select(period => new CampaignParticipationPeriodResponse
                        {
                            Id = period.Id,
                            StartedOn = period.StartedOn,
                            StartedAt = period.StartedAt,
                            EndedOn = period.EndedOn,
                            EndedAt = period.EndedAt,
                        }).ToArray(),
                }).ToArray(),
            MasterAssignments = campaign.MasterAssignments.OrderBy(assignment => assignment.StartedOn)
                .ThenBy(assignment => assignment.StartedAt).ThenBy(assignment => assignment.Id)
                .Select(assignment => new CampaignMasterAssignmentResponse
                {
                    Id = assignment.Id,
                    UserId = assignment.UserId,
                    StartedOn = assignment.StartedOn,
                    StartedAt = assignment.StartedAt,
                    EndedOn = assignment.EndedOn,
                    EndedAt = assignment.EndedAt,
                }).ToArray(),
            Completions = campaign.Completions.OrderBy(completion => completion.CompletedOn)
                .ThenBy(completion => completion.RecordedAt).ThenBy(completion => completion.Id)
                .Select(completion => new CampaignCompletionResponse
                {
                    Id = completion.Id,
                    CompletedOn = completion.CompletedOn,
                    RecordedAt = completion.RecordedAt,
                    ActorUserId = completion.ActorUserId,
                }).ToArray(),
        });

    private static TResponse Map<TResponse>(Campaign campaign, TResponse response) where TResponse : CampaignResponse
    {
        response.Id = campaign.Id;
        response.Name = campaign.Name;
        response.GameId = campaign.GameId;
        response.IsOneshot = campaign.IsOneshot;
        response.Status = campaign.Status.ToString();
        response.CreatedAt = campaign.CreatedAt;
        return response;
    }
}
