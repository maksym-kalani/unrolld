using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class UserFavoriteGameSystemConfiguration : IEntityTypeConfiguration<UserFavoriteGameSystem>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserFavoriteGameSystem> builder)
    {
        builder.HasKey(favorite => new { favorite.UserId, favorite.GameSystemId })
            .HasName("PK_UserFavoriteGameSystems");
        builder.HasQueryFilter(SoftDeleteConfiguration.FilterName, favorite => favorite.GameSystem.DeletedAt == null);
        builder.HasOne<AppUser>().WithMany(user => user.FavoriteGameSystems)
            .HasForeignKey(favorite => favorite.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(favorite => favorite.GameSystem).WithMany()
            .HasForeignKey(favorite => favorite.GameSystemId).OnDelete(DeleteBehavior.Restrict);
    }
}
