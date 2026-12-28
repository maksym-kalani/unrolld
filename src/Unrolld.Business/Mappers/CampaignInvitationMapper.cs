using System.Linq.Expressions;
using Unrolld.Business.Models.Campaign;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

internal static class CampaignInvitationMapper
{
    public static Expression<Func<CampaignInvitation, CampaignInvitationResponse>> Project(IQueryable<User> visibleSenders) =>
        invitation => new CampaignInvitationResponse
        {
            Id = invitation.Id,
            CampaignId = invitation.CampaignId,
            CampaignName = invitation.Campaign.Name,
            CampaignStatus = invitation.Campaign.Status.ToString(),
            SenderUserId = invitation.SenderUserId,
            SenderUsername = visibleSenders.Where(user => user.Id == invitation.SenderUserId)
                .Select(user => user.UserName).SingleOrDefault(),
            CreatedAt = invitation.CreatedAt,
        };
}
