using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.Property(notification => notification.Title).HasMaxLength(Notification.TitleMaxLength);
        builder.Property(notification => notification.Description).HasMaxLength(Notification.DescriptionMaxLength);
        builder.Property(notification => notification.Kind).HasConversion<string>().HasMaxLength(Notification.KindMaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(notification => notification.RecipientId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(notification => new { notification.RecipientId, notification.CreatedAt, notification.Id })
            .IsDescending(false, true, false);
        builder.HasIndex(notification => notification.RecipientId).HasFilter("\"SeenAt\" IS NULL");
        builder.HasIndex(notification => notification.SeenAt).HasFilter("\"SeenAt\" IS NOT NULL");
    }
}
