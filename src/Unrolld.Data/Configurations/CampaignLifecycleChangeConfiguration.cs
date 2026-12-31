using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignLifecycleChangeConfiguration : IEntityTypeConfiguration<CampaignLifecycleChange>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignLifecycleChange> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.Property(change => change.Kind).HasConversion<string>().HasMaxLength(11);
        builder.HasOne(change => change.Campaign).WithMany().HasForeignKey(change => change.CampaignId);
        builder.HasOne<User>().WithMany().HasForeignKey(change => change.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
