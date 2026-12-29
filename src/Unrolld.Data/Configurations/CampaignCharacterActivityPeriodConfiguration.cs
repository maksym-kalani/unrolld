using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignCharacterActivityPeriodConfiguration : IEntityTypeConfiguration<CampaignCharacterActivityPeriod>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignCharacterActivityPeriod> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasOne(period => period.Character).WithMany(character => character.ActivityPeriods)
            .HasForeignKey(period => period.CharacterId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(period => period.CharacterId);
        builder.HasIndex(period => period.CharacterId, "IX_CampaignCharacterActivityPeriods_Open")
            .HasFilter("\"EndedAt\" IS NULL").IsUnique();
    }
}
