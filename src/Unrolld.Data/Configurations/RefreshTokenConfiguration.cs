using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Token).HasMaxLength(64).IsRequired();
        builder.HasIndex(r => r.Token).IsUnique();
        builder.Property(r => r.RevokeReason)
            .HasConversion<string>()
            .HasMaxLength(32);
        builder.HasOne(r => r.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
