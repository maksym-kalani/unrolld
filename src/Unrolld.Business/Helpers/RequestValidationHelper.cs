using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Extensions;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class RequestValidationHelper
{
    private static readonly string[] WeekdayNames = Enum.GetNames<DayOfWeek>();

    public static void ValidateId(long? id)
    {
        if (id is null or <= 0)
            throw new BusinessValidationException(StringConstants.InvalidIdentifier);
    }

    public static void ValidateNormalizedIdentity(Func<string?> normalize, string field)
    {
        string? value;
        try
        {
            value = normalize();
        }
        catch (ArgumentException)
        {
            throw new BusinessValidationException(StringConstants.InvalidNormalizedIdentity.Format(field));
        }

        if (value?.Length > 256 || value?.Contains('\0') == true)
            throw new BusinessValidationException(StringConstants.InvalidNormalizedIdentity.Format(field));
    }

    public static void Validate(object? request)
    {
        if (request is null)
            throw new BusinessValidationException(StringConstants.RequestRequired);

        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), errors, true))
            throw new BusinessValidationException(string.Join(" ", errors.Select(e => e.ErrorMessage)));

        if (request is CreateGameRequest createRequest)
        {
            Validate(createRequest.Links);
            if (createRequest.Tags is { } initialTags)
            {
                ValidateTags(initialTags);
                if (initialTags.Distinct(StringComparer.Ordinal).Count() != initialTags.Length)
                    throw new BusinessValidationException(StringConstants.GameTagAlreadyAssigned);
            }
        }
        else if (request is UpdateGameRequest updateRequest)
            Validate(updateRequest.Links);
        else if (request is GameQueryRequest games)
        {
            if (games.Tags is { } tags)
                ValidateTags(tags);
            if (games.FavoriteUserId.HasValue && games.WishlistUserId.HasValue
                || games.State != GameState.Active && (games.FavoriteUserId ?? games.WishlistUserId).HasValue)
                throw new BusinessValidationException(StringConstants.InvalidGameSelection);
        }
        else if (request is ReplaceUserProfileLinksRequest replaceRequest)
            foreach (var link in replaceRequest.Links ?? [])
                Validate((object?)link);
        else if (request is CreateNotificationRequest notificationRequest)
            ValidateNotificationContext(notificationRequest.Kind, notificationRequest.Context);
        else if (request is MarkNotificationsAsSeenRequest selection)
            foreach (var id in selection.NotificationIds)
                ValidateId(id);
        else if (request is CreateCampaignRequest campaign)
        {
            if (campaign.IsOneshot == false)
            {
                if (campaign.OneshotSessionDate is not null)
                    throw new BusinessValidationException(StringConstants.CampaignSessionDateRequiresOneshot);
                if (campaign.Schedule is null)
                    throw new BusinessValidationException(StringConstants.CampaignScheduleRequired);

                Validate(campaign.Schedule);
            }
            else if (campaign.Schedule is not null)
                throw new BusinessValidationException(StringConstants.CampaignScheduleRequiresRecurring);
        }
        else if (request is UpdateCampaignScheduleRequest schedule)
            ValidateWeekdays(schedule.Weekdays);
        else if (request is ConvertCampaignToRecurringRequest conversion)
            ValidateWeekdays(conversion.Weekdays);
    }

    public static void Validate(IReadOnlyList<GameLinkRequest?>? links)
    {
        if (links is null)
            return;

        foreach (var link in links)
            Validate((object?)link);
    }

    private static void ValidateTags(string[] tags)
    {
        foreach (var value in tags)
            Validate(new GameTagRequest { Value = value });
    }

    private static void ValidateWeekdays(string[] weekdays)
    {
        if (weekdays.Any(day => !WeekdayNames.Contains(day, StringComparer.Ordinal))
            || weekdays.Distinct(StringComparer.Ordinal).Count() != weekdays.Length)
            throw new BusinessValidationException(StringConstants.CampaignScheduleInvalidWeekdays);
    }

    private static void ValidateNotificationContext(NotificationKind kind, NotificationContext context)
    {
        Validate(context);

        var isRecap = kind == NotificationKind.YearlyRecapReady;
        var needsCampaign = !isRecap && kind != NotificationKind.NewFollower;
        var needsInvitation = kind is NotificationKind.InvitationReceived or NotificationKind.InvitationAccepted
            or NotificationKind.InvitationDeclined;
        var needsSession = kind is NotificationKind.SessionDateChanged or NotificationKind.SessionCancelled;
        var needsParticipant = kind == NotificationKind.CampaignParticipantRemoved;
        var needsMasters = kind == NotificationKind.CampaignMasterChanged;

        if (context.ActorUserId.HasValue == isRecap
            || context.RecapId.HasValue != isRecap
            || context.Year.HasValue != isRecap
            || context.CampaignId.HasValue != needsCampaign
            || context.InvitationId.HasValue != needsInvitation
            || context.SessionId.HasValue != needsSession
            || (context.ParticipantUserId is not null) != needsParticipant
            || (context.PreviousMasterUserId is not null) != needsMasters
            || (context.NewMasterUserId is not null) != needsMasters)
            throw new BusinessValidationException(StringConstants.InvalidNotificationContext);

    }
}
