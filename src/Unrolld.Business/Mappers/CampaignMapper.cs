using Unrolld.Business.Models.Campaign;
using Unrolld.Data.Entities;
using Fact = Unrolld.Business.Models.Campaign.CampaignHistoryFact;
using Source = Unrolld.Business.Models.Campaign.CampaignHistorySource;

namespace Unrolld.Business.Mappers;

public static class CampaignMapper
{
    public static CampaignResponse ToResponse(this Campaign campaign, long? masterUserId, IReadOnlyList<long> userIds,
        IReadOnlyList<string>? weekdays = null, long? gameLogoId = null) =>
        new()
        {
            Id = campaign.Id,
            Name = campaign.Name,
            GameId = campaign.GameId,
            GameLogoId = gameLogoId,
            PictureId = campaign.PictureId,
            IsOneshot = campaign.IsOneshot,
            Status = campaign.Status.ToString(),
            CreatedAt = campaign.CreatedAt,
            CreatorUserId = campaign.CreatorUserId,
            MasterUserId = masterUserId,
            UserIds = userIds,
            Schedule = weekdays is not null && campaign.TrackingStartDate is { } start
                ? new CampaignScheduleResponse { Weekdays = weekdays, TrackingStartDate = start } : null,
        };

    internal static CampaignCharacterResponse ToResponse(this CampaignCharacter character, long userId, bool isActive) =>
        new()
        {
            Id = character.Id,
            UserId = userId,
            Name = character.Name,
            IsActive = isActive,
            PictureId = character.PictureId,
        };

    internal static CampaignSessionResponse ToResponse(this CampaignSessionRow row) =>
        new()
        {
            Id = row.Session.Id,
            Date = row.Session.Date,
            MasterUserId = row.MasterUserId,
            Status = row.Status.ToString(),
            IsExplicitlyCancelled = row.Session.IsNotHeld,
            AttendedUserIds = row.Status == CampaignSessionStatus.Held ? row.CoveredUserIds : [],
            AbsentUserIds = row.AbsentUserIds,
        };

    internal static CampaignHistoryItem ToResponse(this CampaignHistoryRow row)
    {
        var (previousStatus, newStatus) = row.LifecycleKind switch
        {
            nameof(CampaignLifecycleChangeKind.Created) => (null, nameof(CampaignStatus.Ongoing)),
            nameof(CampaignLifecycleChangeKind.Paused) => (nameof(CampaignStatus.Ongoing), nameof(CampaignStatus.Paused)),
            nameof(CampaignLifecycleChangeKind.Resumed) => (nameof(CampaignStatus.Paused), nameof(CampaignStatus.Ongoing)),
            nameof(CampaignLifecycleChangeKind.Reactivated) => (nameof(CampaignStatus.Ended), nameof(CampaignStatus.Ongoing)),
            _ when row.Fact == Fact.CampaignCompleted => (row.PreviousStatus, nameof(CampaignStatus.Ended)),
            _ => ((string?)null, (string?)null),
        };
        return new CampaignHistoryItem
        {
            Kind = row.LifecycleKind is { } lifecycleKind ? $"Campaign{lifecycleKind}" : row.Fact.ToString(),
            ActorUserId = row.ActorUserId,
            EffectiveOn = row.EffectiveOn,
            RecordedAt = row.RecordedAt,
            Context = new CampaignHistoryContext
            {
                Cause = row.Fact == Fact.CampaignMasterAssignmentEnded
                    ? nameof(CampaignHistoryCause.AccountDeletionWithoutSuccessor) : row.Cause,
                ParticipantUserId = row.Source == Source.Participation ? row.UserId : null,
                MasterUserId = row.Fact is Fact.CampaignMasterAssigned or Fact.CampaignMasterAssignmentEnded
                    ? row.UserId : null,
                PreviousMasterUserId = row.PreviousMasterUserId,
                NewMasterUserId = row.Fact == Fact.CampaignMasterChanged ? row.UserId : null,
                PreviousStatus = previousStatus,
                NewStatus = newStatus,
                InitialIsOneshot = row.LifecycleKind == nameof(CampaignLifecycleChangeKind.Created) ? row.NewIsOneshot : null,
                PreviousIsOneshot = row.PreviousIsOneshot,
                NewIsOneshot = row.LifecycleKind == nameof(CampaignLifecycleChangeKind.ModeChanged) ? row.NewIsOneshot : null,
            },
        };
    }
}
