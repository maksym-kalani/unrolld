using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class UserWishlistGameConfiguration : IEntityTypeConfiguration<UserWishlistGame>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserWishlistGame> builder)
    {
        builder.HasKey(selection => new { selection.UserId, selection.GameId })
            .HasName("PK_UserWishlistGames");
        builder.HasQueryFilter(QueryFilterNames.SoftDelete, selection => selection.Game.DeletedAt == null);
        builder.HasOne<User>().WithMany(user => user.WishlistGames)
            .HasForeignKey(selection => selection.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(selection => selection.Game).WithMany()
            .HasForeignKey(selection => selection.GameId).OnDelete(DeleteBehavior.Restrict);
    }
}
