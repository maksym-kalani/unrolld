using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class UserProfileLinkConfiguration : IEntityTypeConfiguration<UserProfileLink>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserProfileLink> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Label).HasMaxLength(200).IsRequired();
        builder.Property(link => link.Url).HasMaxLength(2000).IsRequired();
        builder.HasIndex(link => new { link.UserId, link.Position }).IsUnique();
        builder.HasOne(link => link.User).WithMany(user => user.ProfileLinks)
            .HasForeignKey(link => link.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
