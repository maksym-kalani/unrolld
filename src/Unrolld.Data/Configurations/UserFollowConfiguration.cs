using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class UserFollowConfiguration : IEntityTypeConfiguration<UserFollow>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserFollow> builder)
    {
        builder.HasKey(follow => new { follow.FollowerId, follow.FollowedId }).HasName("PK_UserFollows");
        builder.HasIndex(follow => new { follow.FollowedId, follow.FollowerId });
        builder.HasOne<User>().WithMany().HasForeignKey(follow => follow.FollowerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(follow => follow.FollowedId).OnDelete(DeleteBehavior.Restrict);
    }
}
