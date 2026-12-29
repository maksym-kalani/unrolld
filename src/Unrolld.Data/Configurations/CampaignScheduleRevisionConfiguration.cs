using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignScheduleRevisionConfiguration : IEntityTypeConfiguration<CampaignScheduleRevision>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignScheduleRevision> builder)
    {
        builder.Property(revision => revision.Id).UseIdentityAlwaysColumn();
        builder.HasOne(revision => revision.Campaign).WithMany(campaign => campaign.ScheduleRevisions)
            .HasForeignKey(revision => revision.CampaignId);
        builder.HasIndex(revision => new { revision.CampaignId, revision.Revision }).IsUnique();
    }
}
