using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class GameLinkConfiguration : IEntityTypeConfiguration<GameLink>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameLink> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Name).HasMaxLength(200).IsRequired();
        builder.Property(link => link.Url).HasMaxLength(2000).IsRequired();
        builder.HasOne(link => link.Game).WithMany(game => game.Links)
            .HasForeignKey(link => link.GameId).OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(QueryFilterNames.SoftDelete, link => link.Game.DeletedAt == null);
    }
}
