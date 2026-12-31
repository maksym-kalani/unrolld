namespace Unrolld.Data.Entities;

public enum NotificationKind
{
    NewFollower = 1,
    InvitationReceived,
    InvitationAccepted,
    InvitationDeclined,
    SessionDateChanged,
    SessionCancelled,
    CampaignCompleted,
    CampaignParticipantLeft,
    CampaignParticipantRemoved,
    CampaignMasterChanged,
    CampaignDaysChanged,
    CampaignModeChanged,
    YearlyRecapReady,
}
