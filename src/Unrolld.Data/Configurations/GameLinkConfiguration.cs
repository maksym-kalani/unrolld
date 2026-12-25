using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class GameLinkConfiguration : IEntityTypeConfiguration<GameLink>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameLink> builder)
    {
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Name).HasMaxLength(200).IsRequired();
        builder.Property(link => link.Url).HasMaxLength(2000).IsRequired();
        builder.HasOne(link => link.Game).WithMany(system => system.Links)
            .HasForeignKey(link => link.GameId).OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(SoftDeleteConfiguration.FilterName, link => link.Game.DeletedAt == null);
    }
}
