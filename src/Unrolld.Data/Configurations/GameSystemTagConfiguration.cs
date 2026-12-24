using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class GameSystemTagConfiguration : IEntityTypeConfiguration<GameSystemTag>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameSystemTag> builder)
    {
        builder.HasKey(tag => tag.Id);
        builder.Property(tag => tag.Value).HasMaxLength(64).UseCollation("C").IsRequired();
        builder.HasIndex(tag => new { tag.GameSystemId, tag.Value }).IsUnique();
        builder.HasOne(tag => tag.GameSystem).WithMany(system => system.Tags)
            .HasForeignKey(tag => tag.GameSystemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(SoftDeleteConfiguration.FilterName, tag => tag.GameSystem.DeletedAt == null);
    }
}
