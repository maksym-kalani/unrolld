using System.Text;

namespace Unrolld.Business.Constants;

public static class StringConstants
{
    // Authentication
    public const string EmailAlreadyInUse = "Email is already in use.";
    public const string UsernameAlreadyInUse = "Username is already in use.";
    public const string AccountLockedOut = "Account is locked out. Please try again later.";
    public const string InvalidUsernameOrPassword = "Invalid username or password.";
    public const string TokenReuseDetected = "Token reuse detected. All sessions have been revoked.";
    public const string InvalidOrExpiredRefreshToken = "Invalid or expired refresh token.";
    public const string UserIdNotFoundInToken = "User ID not found in token.";
    public static readonly CompositeFormat BannedPermanently = CompositeFormat.Parse("You are permanently banned. Reason: {0}");
    public static readonly CompositeFormat BannedTemporarily = CompositeFormat.Parse("You are banned until {0:u}. Reason: {1}");
    public const string UserNameClaim = "username";

    // Password reset
    public const string PasswordResetFailed = "Password reset failed.";
    public const string PasswordResetTokenSubject = "Password Reset";

    // Password change
    public const string IncorrectCurrentPassword = "Current password is incorrect.";

    // Password validation
    public const string PasswordValidationFailed = "Password validation failed.";

    // Authorization / JWT
    public const string AuthenticationRequired = "Authentication required.";
    public const string InsufficientPermissions = "Insufficient permissions.";
    public const string JwtKeyTooShort = "JWT key must contain at least 32 UTF-8 bytes for HS256.";
    public const string DevJwtKeyInProduction = "Development JWT key must not be used in production.";
    public const string SecurityStampClaim = "stamp";

    // General
    public const string RequestRequired = "A request is required.";
    public const string InvalidIdentifier = "A valid identifier is required.";
    public static readonly CompositeFormat InvalidNormalizedIdentity = CompositeFormat.Parse("The normalized {0} field is invalid or exceeds its storage limit.");
    public const string InvalidRoleInput = "Invalid role. Valid roles: Admin, Moderator, User.";
    public const string InternalError = "An internal error occurred";
    public const string InvalidField = "The field is invalid.";
    public static readonly CompositeFormat UserNotFound = CompositeFormat.Parse("User '{0}' not found.");
    public static readonly CompositeFormat InvalidRole = CompositeFormat.Parse("Invalid role '{0}'. Valid roles: {1}");
    public static readonly CompositeFormat UserAlreadyHasRole = CompositeFormat.Parse("User already has role '{0}'.");

    // Paged queries
    public static readonly CompositeFormat UnsupportedSortField = CompositeFormat.Parse("Sort field '{0}' is not supported. Supported fields: {1}.");
    public const string PageTooLarge = "Requested page is too large.";

    // Role assignment
    public const string CannotAssignRoleToSelf = "You cannot assign roles to your own account.";
    public const string RoleAssignmentFailed = "The role could not be assigned.";

    // Bans
    public const string CannotBanSelf = "You cannot ban yourself.";
    public const string InsufficientPrivilegeToBan = "You don't have privileges to ban or unban this user.";
    public const string BannedUntilMustBeFuture = "BannedUntil must be a future UTC date.";
    public const string UserNotCurrentlyBanned = "User is not currently banned.";
    public const string MultipleActiveBans = "The account has multiple active bans. No changes were made.";
    public const string SupersededByNewBan = "Superseded by new ban.";

    // Reviews
    public const string EditExistingReview = "Edit your existing review.";
    public const string GameNotFound = "Game not found.";
    public const string GameTagAlreadyAssigned = "The game already has this tag.";
    public const string InvalidGameSelection = "Select one user list for active games only.";
    public const string GameTagsRequireActiveState = "Tag filters require active games.";
    public const string ReviewNotFound = "Review not found.";

    // Profile favorites
    public const string FavoriteGameAlreadyAdded = "The game is already a favorite.";
    public const string FavoriteGameNotFound = "Favorite game not found.";
    public const string WishlistGameAlreadyAdded = "The game is already on the wishlist.";
    public const string WishlistGameNotFound = "Wishlist game not found.";

    // User follows
    public const string CannotFollowSelf = "You cannot follow yourself.";
    public const string InvalidFollowFilter = "Specify true or false. Repeated values must agree.";
    public const string UserAlreadyFollowed = "You already follow this account.";
    public const string UserFollowNotFound = "Follow not found.";
    public const string NewFollowerTitle = "New follower";
    public const string NewFollowerDescription = "A user followed you.";

    // Campaign participation
    public const string CampaignNotFound = "Campaign not found.";
    public const string CampaignCharacterNotFound = "Campaign character not found.";
    public const string CampaignParticipantNotFound = "Active participant not found.";
    public const string CampaignEnded = "The campaign has ended.";
    public const string CampaignStatusUnchanged = "The campaign already has the requested status.";
    public const string CampaignAlreadyParticipating = "The account already participates in the campaign.";
    public const string CampaignFull = "The campaign has reached its participant limit.";
    public const string CampaignMasterMustTransfer = "Transfer the master role before leaving the campaign.";
    public const string CampaignCannotRemoveProtectedParticipant = "The creator and current master cannot be removed.";
    public const string CampaignCannotRemoveSelf = "Use the departure operation to leave the campaign.";
    public const string CampaignAlreadyMaster = "The participant is already the current master.";
    public const string CampaignChangedConcurrently = "The campaign or a participant changed concurrently.";
    public const string CampaignParticipantLeftTitle = "Campaign participant left";
    public const string CampaignParticipantLeftDescription = "A participant left the campaign.";
    public const string CampaignParticipantRemovedTitle = "Campaign participant removed";
    public const string CampaignParticipantRemovedDescription = "A participant was removed from the campaign.";
    public const string CampaignMasterChangedTitle = "Campaign master changed";
    public const string CampaignMasterChangedDescription = "The campaign has a new master.";
    public const string CampaignCompletedTitle = "Campaign completed";
    public const string CampaignCompletedDescription = "The campaign has ended.";

    // Campaign sessions
    public const string CampaignSessionNotFound = "Campaign session not found.";
    public const string CampaignSessionDateRequiresOneshot = "Only oneshots can receive a first session date.";
    public const string CampaignSessionDateBeforeCreation = "The session date cannot be before campaign creation.";
    public const string CampaignSessionDateRequiresOngoing = "The campaign must be Ongoing to assign a session date.";
    public const string CampaignSessionRecordingRequiresRecurring = "Only recurring campaigns can record occurrences.";
    public const string CampaignSessionDateChangedTitle = "Campaign session date changed";
    public const string CampaignSessionDateChangedDescription = "The campaign session date changed.";
    public const string CampaignScheduleRequired = "A recurring campaign requires a schedule.";
    public const string CampaignScheduleRequiresRecurring = "Only recurring campaigns can have a schedule.";
    public const string CampaignScheduleInvalidWeekdays = "Select distinct weekday names from Sunday through Saturday.";
    public const string CampaignScheduleStartBeforeCreation = "Tracking cannot start before campaign creation.";
    public const string CampaignScheduleStartSkipsSession = "Tracking cannot start after a recorded session.";
    public const string CampaignScheduleCalendarLimit = "The schedule cannot fit the required sessions in the calendar.";
    public const string CampaignDaysChangedTitle = "Campaign weekdays changed";
    public const string CampaignDaysChangedDescription = "The recurring weekdays for the campaign changed.";
    public const string CampaignAlreadyRecurring = "The campaign is already recurring.";
    public const string CampaignModeChangedTitle = "Campaign is now recurring";
    public const string CampaignModeChangedDescription = "The oneshot campaign now follows a recurring schedule.";
    public const string CampaignSessionDateOccupied = "Another campaign session already uses that date.";
    public const string CampaignSessionMoveRequiresCurrentOrFuture = "Only sessions dated today or later can move to a new date that is today or later.";
    public const string CampaignSessionAbsenceRequiresDate = "The session must have a date to mark an absence.";
    public const string CampaignSessionAbsenceRequiresParticipation = "The participant has no participation period covering the session date.";
    public const string CampaignSessionCancellationRequiresDatedRecurring = "Only dated recurring sessions support cancellation and reversal.";
    public const string CampaignSessionAlreadyCancelled = "The session is already cancelled.";
    public const string CampaignSessionNotExplicitlyCancelled = "Only an explicit cancellation can be undone.";
    public const string CampaignSessionDeleteRequiresPast = "Only past recurring sessions can be deleted.";

    // Campaign invitations
    public const string CampaignInvitationNotFound = "Campaign invitation not found.";
    public const string CampaignInvitationAlreadyPending = "The account already has a pending invitation.";
    public const string CampaignInvitationAlreadyAnswered = "The invitation already has a response.";
    public const string InvitationReceivedTitle = "Campaign invitation";
    public const string InvitationReceivedDescription = "You received a campaign invitation.";
    public const string InvitationAcceptedTitle = "Campaign invitation accepted";
    public const string InvitationAcceptedDescription = "The recipient accepted your invitation.";
    public const string InvitationDeclinedTitle = "Campaign invitation declined";
    public const string InvitationDeclinedDescription = "The recipient declined your invitation.";

    // Notifications
    public const string YearlyRecapReadyTitle = "Your yearly play recap is ready";
    public const string YearlyRecapReadyDescription = "View your recorded play for the year.";
    public const string InvalidNotificationContext = "The context fields must match the notification kind.";
    public const string NotificationSelectionNotFound = "One or more notifications are not available.";

    // Stored files
    public const string AccountNotFound = "Account not found.";
    public const string StoredFileNotFound = "File not found.";
    public const string StoredFileChangedConcurrently = "The file changed concurrently.";
    public const string InvalidStoredFileName = "The file name is invalid.";
    public const string InvalidStoredFileType = "The file extension and media type do not match.";
    public const string InvalidStoredFileFormat = "The file format is malformed or unsupported.";
    public const string StoredFileSinglePartRequired = "The form must contain one file part named file.";
    public const string EmptyStoredFile = "File is empty.";
    public const string StoredFileTooLarge = "File exceeds the size limit.";
    public const string StoredFileAttachmentCapReached = "A game can have no more than ten documents.";

    // User deletion
    public const string AccountChangedConcurrently = "The account changed concurrently.";
    public const string UserAlreadyDeleted = "User is already deleted.";
}
