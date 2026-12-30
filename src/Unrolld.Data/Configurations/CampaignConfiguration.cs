using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignConfiguration : IEntityTypeConfiguration<Campaign>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Campaign> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.Property(campaign => campaign.Name).HasMaxLength(200).IsRequired();
        builder.Property(campaign => campaign.Status).HasConversion<string>().HasMaxLength(7);
        builder.Property(campaign => campaign.Version).IsRowVersion();
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(campaign => campaign.PictureId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Game>().WithMany().HasForeignKey(campaign => campaign.GameId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(campaign => campaign.CreatorUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
