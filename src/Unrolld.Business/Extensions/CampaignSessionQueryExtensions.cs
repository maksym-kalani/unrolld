using System.Linq.Expressions;
using Unrolld.Business.Models.Campaign;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Extensions;

internal static class CampaignSessionQueryExtensions
{
    public static Expression<Func<CampaignSession, CampaignSessionRow>> SessionProjection(this AppDbContext context,
        DateOnly today) => session => new CampaignSessionRow
        {
            Session = session,
            CoveredUserIds = context.CampaignParticipants.Where(participant => participant.CampaignId == session.CampaignId
                && participant.Periods.Any(period => period.StartedOn <= session.Date
                    && (period.EndedOn == null || period.EndedOn >= session.Date))
                && !session.Absences.Any(absence => absence.ParticipantId == participant.Id))
                .OrderBy(participant => participant.UserId).Select(participant => participant.UserId).ToArray(),
            AbsentUserIds = session.Absences.OrderBy(absence => absence.Participant.UserId)
                .Select(absence => absence.Participant.UserId).ToArray(),
            MasterUserId = context.CampaignMasterAssignments
                .Where(assignment => assignment.CampaignId == session.CampaignId
                    && assignment.StartedOn <= session.Date
                    && (assignment.EndedOn == null || assignment.EndedOn >= session.Date)
                    && !context.CampaignMasterAssignments.Any(next => next.CampaignId == session.CampaignId
                        && next.PreviousAssignmentId == assignment.Id && next.StartedOn <= session.Date))
                .Select(assignment => (long?)assignment.UserId).SingleOrDefault(),
            Status = session.IsNotHeld
                ? CampaignSessionStatus.Cancelled
                : session.Date == null || session.Date >= today
                    ? CampaignSessionStatus.Planned
                    : (context.CampaignLifecycleChanges.Any(change => change.CampaignId == session.CampaignId
                        && change.EffectiveOn == session.Date
                        && (change.Kind == CampaignLifecycleChangeKind.Resumed
                            || change.Kind == CampaignLifecycleChangeKind.Reactivated))
                        || 1 + context.CampaignLifecycleChanges.Count(change => change.CampaignId == session.CampaignId
                            && change.EffectiveOn < session.Date && (change.Kind == CampaignLifecycleChangeKind.Resumed
                                || change.Kind == CampaignLifecycleChangeKind.Reactivated))
                        > context.CampaignLifecycleChanges.Count(change => change.CampaignId == session.CampaignId
                            && change.EffectiveOn < session.Date && change.Kind == CampaignLifecycleChangeKind.Paused)
                        + context.CampaignCompletions.Count(completion => completion.CampaignId == session.CampaignId
                            && completion.CompletedOn < session.Date && completion.PreviousStatus == CampaignStatus.Ongoing))
                        ? CampaignSessionStatus.Held
                        : CampaignSessionStatus.Cancelled,
        };
}
