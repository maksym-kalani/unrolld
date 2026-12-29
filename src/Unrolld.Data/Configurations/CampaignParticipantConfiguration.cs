using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignParticipantConfiguration : IEntityTypeConfiguration<CampaignParticipant>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignParticipant> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasAlternateKey(participant => new { participant.CampaignId, participant.UserId });
        builder.HasOne<Campaign>().WithMany(campaign => campaign.Participants)
            .HasForeignKey(participant => participant.CampaignId);
        builder.HasOne<User>().WithMany().HasForeignKey(participant => participant.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
