using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class PendingEmailConfiguration : IEntityTypeConfiguration<PendingEmail>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PendingEmail> builder)
    {
        builder.Property(email => email.Id).UseIdentityAlwaysColumn();
        builder.HasOne<User>().WithMany().HasForeignKey(email => email.RecipientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
