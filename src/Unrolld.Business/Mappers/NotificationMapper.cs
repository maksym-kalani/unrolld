using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Notifications;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class NotificationMapper
{
    public static Notification ToEntity(this CreateNotificationRequest request, DateTime createdAt) => new()
    {
        RecipientId = request.RecipientId,
        Title = request.Title,
        Description = request.Description,
        Kind = request.Kind,
        ActorUserId = request.Context.ActorUserId,
        ParticipantUserId = request.Context.ParticipantUserId,
        PreviousMasterUserId = request.Context.PreviousMasterUserId,
        NewMasterUserId = request.Context.NewMasterUserId,
        CampaignId = request.Context.CampaignId,
        InvitationId = request.Context.InvitationId,
        SessionId = request.Context.SessionId,
        RecapId = request.Context.RecapId,
        Year = request.Context.Year,
        CreatedAt = createdAt,
    };

    public static NotificationResponse ToResponse(this Notification notification,
        CampaignInvitationResponse? pendingInvitation = null) => new()
        {
            Id = notification.Id,
            Title = notification.Title,
            Description = notification.Description,
            Kind = notification.Kind.ToString(),
            Context = new NotificationContext
            {
                ActorUserId = notification.ActorUserId,
                ParticipantUserId = notification.ParticipantUserId,
                PreviousMasterUserId = notification.PreviousMasterUserId,
                NewMasterUserId = notification.NewMasterUserId,
                CampaignId = notification.CampaignId,
                InvitationId = notification.InvitationId,
                SessionId = notification.SessionId,
                RecapId = notification.RecapId,
                Year = notification.Year,
            },
            CreatedAt = notification.CreatedAt,
            IsSeen = notification.SeenAt.HasValue,
            PendingInvitation = pendingInvitation,
        };
}
