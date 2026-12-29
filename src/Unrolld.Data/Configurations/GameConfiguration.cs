using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;
using Unrolld.Data.Extensions;

namespace Unrolld.Data.Configurations;

public sealed class GameConfiguration : IEntityTypeConfiguration<Game>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Game> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.ConfigureSoftDelete();
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.LogoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.ArtworkId).OnDelete(DeleteBehavior.Restrict);
    }
}
