using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public class UserBanConfiguration : IEntityTypeConfiguration<UserBan>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserBan> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasKey(b => b.Id);

        builder.Property(b => b.Reason)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(b => b.UnbanReason)
            .HasMaxLength(500);

        builder.HasOne(b => b.User)
            .WithMany()
            .HasForeignKey(b => b.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(b => b.BannedByUser)
            .WithMany()
            .HasForeignKey(b => b.BannedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(b => b.UnbannedByUser)
            .WithMany()
            .HasForeignKey(b => b.UnbannedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(b => b.UserId)
            .HasDatabaseName("IX_UserBans_UserId");
        builder.HasIndex([nameof(UserBan.UserId)], "IX_UserBans_UserId_Active")
            .HasFilter("\"UnbannedAt\" IS NULL");
    }
}
