using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class GameSystemConfiguration : IEntityTypeConfiguration<GameSystem>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameSystem> builder)
    {
        builder.ConfigureSoftDelete();
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.LogoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.ArtworkId).OnDelete(DeleteBehavior.Restrict);
    }
}
