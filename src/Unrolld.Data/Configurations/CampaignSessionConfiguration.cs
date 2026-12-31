using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignSessionConfiguration : IEntityTypeConfiguration<CampaignSession>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignSession> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasOne(session => session.Campaign).WithMany().HasForeignKey(session => session.CampaignId);
        builder.HasIndex(session => new { session.CampaignId, session.Date });
        builder.HasIndex(session => new { session.CampaignId, session.ScheduledOn }).IsUnique()
            .HasFilter("\"ScheduledOn\" IS NOT NULL");
    }
}
