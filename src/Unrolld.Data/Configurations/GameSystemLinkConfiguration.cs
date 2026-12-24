using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class GameSystemLinkConfiguration : IEntityTypeConfiguration<GameSystemLink>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameSystemLink> builder)
    {
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Name).HasMaxLength(200).IsRequired();
        builder.Property(link => link.Url).HasMaxLength(2000).IsRequired();
        builder.HasOne(link => link.GameSystem).WithMany(system => system.Links)
            .HasForeignKey(link => link.GameSystemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(SoftDeleteConfiguration.FilterName, link => link.GameSystem.DeletedAt == null);
    }
}
