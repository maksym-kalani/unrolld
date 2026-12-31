using System.Linq.Expressions;
using NodaTime;
using Unrolld.Business.Models.Campaign;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

internal static class CampaignInvitationMapper
{
    public static CampaignInvitationResponse WithLocalTime(this CampaignInvitationResponse invitation, DateTimeZone zone)
    {
        invitation.CreatedAtLocal = Instant.FromDateTimeUtc(invitation.CreatedAt).InZone(zone).ToDateTimeOffset();
        return invitation;
    }

    public static Expression<Func<CampaignInvitation, CampaignInvitationResponse>> Project(IQueryable<User> visibleSenders,
        IQueryable<Game> games) =>
        invitation => new CampaignInvitationResponse
        {
            Id = invitation.Id,
            CampaignId = invitation.CampaignId,
            CampaignName = invitation.Campaign.Name,
            CampaignStatus = invitation.Campaign.Status.ToString(),
            SenderUserId = invitation.SenderUserId,
            SenderUsername = visibleSenders.Where(user => user.Id == invitation.SenderUserId)
                .Select(user => user.UserName).SingleOrDefault(),
            SenderProfilePictureId = visibleSenders.Where(user => user.Id == invitation.SenderUserId)
                .Select(user => user.ProfilePictureId).SingleOrDefault(),
            GameLogoId = games.Where(game => game.Id == invitation.Campaign.GameId).Select(game => game.LogoId).FirstOrDefault(),
            CreatedAt = invitation.CreatedAt,
        };
}
