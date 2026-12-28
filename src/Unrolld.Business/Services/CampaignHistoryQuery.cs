using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Campaign;
using Unrolld.Data;
using Fact = Unrolld.Business.Models.Campaign.CampaignHistoryFact;
using Source = Unrolld.Business.Models.Campaign.CampaignHistorySource;

namespace Unrolld.Business.Services;

internal static class CampaignHistoryQuery
{
    public static IQueryable<CampaignHistoryRow> ForCampaign(AppDbContext context, Guid campaignId)
    {
        var periods = context.CampaignParticipants.AsNoTracking().Where(participant => participant.CampaignId == campaignId)
            .SelectMany(participant => participant.Periods, (participant, period) => new { participant.UserId, Period = period });
        var masters = context.CampaignMasterAssignments.AsNoTracking().Where(item => item.CampaignId == campaignId);

        var lifecycle = context.CampaignLifecycleChanges.AsNoTracking().Where(change => change.CampaignId == campaignId)
            .Select(change => new CampaignHistoryRow
            {
                Source = Source.Lifecycle,
                SourceId = change.Id,
                IsEnd = false,
                EffectiveOn = change.EffectiveOn,
                RecordedAt = change.RecordedAt,
                ActorUserId = change.ActorUserId,
                Fact = Fact.Lifecycle,
                Cause = null,
                UserId = null,
                PreviousMasterUserId = null,
                PreviousStatus = null,
                LifecycleKind = change.Kind.ToString(),
                PreviousIsOneshot = change.PreviousIsOneshot,
                NewIsOneshot = change.NewIsOneshot,
            });
        var participationStarts = periods.Select(item => new CampaignHistoryRow
        {
            Source = Source.Participation,
            SourceId = item.Period.Id,
            IsEnd = false,
            EffectiveOn = item.Period.StartedOn,
            RecordedAt = item.Period.StartedAt,
            ActorUserId = item.Period.StartedByUserId,
            Fact = Fact.CampaignParticipationStarted,
            Cause = item.Period.StartCause.ToString(),
            UserId = item.UserId,
            PreviousMasterUserId = null,
            PreviousStatus = null,
            LifecycleKind = null,
            PreviousIsOneshot = null,
            NewIsOneshot = null,
        });
        var participationEnds = periods.Where(item => item.Period.EndedAt != null)
            .Select(item => new CampaignHistoryRow
            {
                Source = Source.Participation,
                SourceId = item.Period.Id,
                IsEnd = true,
                EffectiveOn = item.Period.EndedOn!.Value,
                RecordedAt = item.Period.EndedAt!.Value,
                ActorUserId = item.Period.EndedByUserId!,
                Fact = Fact.CampaignParticipationEnded,
                Cause = item.Period.EndCause!.Value.ToString(),
                UserId = item.UserId,
                PreviousMasterUserId = null,
                PreviousStatus = null,
                LifecycleKind = null,
                PreviousIsOneshot = null,
                NewIsOneshot = null,
            });
        var masterStarts = masters.Select(item => new CampaignHistoryRow
        {
            Source = Source.Master,
            SourceId = item.Id,
            IsEnd = false,
            EffectiveOn = item.StartedOn,
            RecordedAt = item.StartedAt,
            ActorUserId = item.StartedByUserId,
            Fact = item.PreviousAssignmentId == null ? Fact.CampaignMasterAssigned : Fact.CampaignMasterChanged,
            Cause = item.StartCause.ToString(),
            UserId = item.UserId,
            PreviousMasterUserId = item.PreviousAssignment!.UserId,
            PreviousStatus = null,
            LifecycleKind = null,
            PreviousIsOneshot = null,
            NewIsOneshot = null,
        });
        var masterEnds = masters.Where(item => item.EndedAt != null && !masters.Any(next => next.PreviousAssignmentId == item.Id))
            .Select(item => new CampaignHistoryRow
            {
                Source = Source.Master,
                SourceId = item.Id,
                IsEnd = true,
                EffectiveOn = item.EndedOn!.Value,
                RecordedAt = item.EndedAt!.Value,
                ActorUserId = item.EndedByUserId!,
                Fact = Fact.CampaignMasterAssignmentEnded,
                Cause = null,
                UserId = item.UserId,
                PreviousMasterUserId = null,
                PreviousStatus = null,
                LifecycleKind = null,
                PreviousIsOneshot = null,
                NewIsOneshot = null,
            });
        var completions = context.CampaignCompletions.AsNoTracking().Where(item => item.CampaignId == campaignId)
            .Select(item => new CampaignHistoryRow
            {
                Source = Source.Completion,
                SourceId = item.Id,
                IsEnd = false,
                EffectiveOn = item.CompletedOn,
                RecordedAt = item.RecordedAt,
                ActorUserId = item.ActorUserId,
                Fact = Fact.CampaignCompleted,
                Cause = item.Cause.ToString(),
                UserId = null,
                PreviousMasterUserId = null,
                PreviousStatus = item.PreviousStatus.ToString(),
                LifecycleKind = null,
                PreviousIsOneshot = null,
                NewIsOneshot = null,
            });

        return lifecycle.Concat(participationStarts).Concat(participationEnds).Concat(masterStarts).Concat(masterEnds)
            .Concat(completions);
    }
}
