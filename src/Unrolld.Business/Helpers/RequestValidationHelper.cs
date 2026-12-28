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
    public static void ValidateId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Contains('\0'))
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
            Validate(createRequest.Links);
        else if (request is UpdateGameRequest updateRequest)
            Validate(updateRequest.Links);
        else if (request is GameQueryRequest { Tags: { } tags })
            foreach (var value in tags)
                Validate(new GameTagRequest { Value = value });
        else if (request is ReplaceUserProfileLinksRequest replaceRequest)
            foreach (var link in replaceRequest.Links ?? [])
                Validate((object?)link);
        else if (request is CreateNotificationRequest notificationRequest)
            ValidateNotificationContext(notificationRequest.Kind, notificationRequest.Context);
        else if (request is CreateCampaignRequest { IsOneshot: false, OneshotSessionDate: not null })
            throw new BusinessValidationException(StringConstants.CampaignSessionDateRequiresOneshot);
    }

    public static void Validate(IReadOnlyList<GameLinkRequest?>? links)
    {
        if (links is null)
            return;

        foreach (var link in links)
            Validate((object?)link);
    }

    private static void ValidateNotificationContext(NotificationKind kind, NotificationContext context)
    {
        Validate(context);

        var needsCampaign = kind != NotificationKind.NewFollower;
        var needsInvitation = kind is NotificationKind.InvitationReceived or NotificationKind.InvitationAccepted
            or NotificationKind.InvitationDeclined;
        var needsSession = kind is NotificationKind.SessionDateChanged or NotificationKind.SessionCancelled;
        var needsParticipant = kind == NotificationKind.CampaignParticipantRemoved;
        var needsMasters = kind == NotificationKind.CampaignMasterChanged;

        if (context.CampaignId.HasValue != needsCampaign
            || context.InvitationId.HasValue != needsInvitation
            || context.SessionId.HasValue != needsSession
            || (context.ParticipantUserId is not null) != needsParticipant
            || (context.PreviousMasterUserId is not null) != needsMasters
            || (context.NewMasterUserId is not null) != needsMasters)
            throw new BusinessValidationException(StringConstants.InvalidNotificationContext);

        if (context.CampaignId == Guid.Empty || context.InvitationId == Guid.Empty || context.SessionId == Guid.Empty)
            throw new BusinessValidationException(StringConstants.InvalidIdentifier);

        if (needsParticipant)
            ValidateId(context.ParticipantUserId);
        if (needsMasters)
        {
            ValidateId(context.PreviousMasterUserId);
            ValidateId(context.NewMasterUserId);
        }
    }
}
