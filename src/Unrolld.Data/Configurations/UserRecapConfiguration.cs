using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class UserRecapConfiguration : IEntityTypeConfiguration<UserRecap>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserRecap> builder)
    {
        builder.Property(recap => recap.Id).UseIdentityAlwaysColumn();
        builder.Property(recap => recap.Metrics).HasColumnType("jsonb");
        builder.HasOne<User>().WithMany().HasForeignKey(recap => recap.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(recap => new { recap.UserId, recap.Year }).IsUnique();
    }
}
