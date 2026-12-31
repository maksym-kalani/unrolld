using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignSkippedOccurrenceConfiguration : IEntityTypeConfiguration<CampaignSkippedOccurrence>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignSkippedOccurrence> builder)
    {
        builder.HasKey(occurrence => new { occurrence.CampaignId, occurrence.ScheduledOn });
        builder.HasOne<Campaign>().WithMany().HasForeignKey(occurrence => occurrence.CampaignId);
    }
}
