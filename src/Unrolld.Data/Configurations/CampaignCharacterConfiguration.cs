using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignCharacterConfiguration : IEntityTypeConfiguration<CampaignCharacter>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignCharacter> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.Property(character => character.Name).HasMaxLength(200);
        builder.HasOne(character => character.Participant).WithMany()
            .HasForeignKey(character => character.CampaignParticipantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany()
            .HasForeignKey(character => character.PictureId).OnDelete(DeleteBehavior.Restrict);
    }
}
