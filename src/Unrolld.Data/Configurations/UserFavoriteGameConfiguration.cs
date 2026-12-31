using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class UserFavoriteGameConfiguration : IEntityTypeConfiguration<UserFavoriteGame>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserFavoriteGame> builder)
    {
        builder.HasKey(favorite => new { favorite.UserId, favorite.GameId })
            .HasName("PK_UserFavoriteGames");
        builder.HasQueryFilter(QueryFilterNames.SoftDelete, favorite => favorite.Game.DeletedAt == null);
        builder.HasOne<User>().WithMany(user => user.FavoriteGames)
            .HasForeignKey(favorite => favorite.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(favorite => favorite.Game).WithMany()
            .HasForeignKey(favorite => favorite.GameId).OnDelete(DeleteBehavior.Restrict);
    }
}
