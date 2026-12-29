using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class GameTagConfiguration : IEntityTypeConfiguration<GameTag>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameTag> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasKey(tag => tag.Id);
        builder.Property(tag => tag.Value).HasMaxLength(64).UseCollation("C").IsRequired();
        builder.HasIndex(tag => new { tag.GameId, tag.Value }).IsUnique();
        builder.HasOne(tag => tag.Game).WithMany(game => game.Tags)
            .HasForeignKey(tag => tag.GameId).OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(QueryFilterNames.SoftDelete, tag => tag.Game.DeletedAt == null);
    }
}
