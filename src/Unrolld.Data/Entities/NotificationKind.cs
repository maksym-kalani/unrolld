namespace Unrolld.Data.Entities;

public enum NotificationKind
{
    NewFollower = 1,
    InvitationReceived,
    InvitationAccepted,
    InvitationDeclined,
    SessionDateChanged,
    SessionCancelled,
    GameCompleted,
    GameParticipantLeft,
    GameParticipantRemoved,
    GameMasterChanged,
}
