using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class RoleAssignmentAuditConfiguration : IEntityTypeConfiguration<RoleAssignmentAudit>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RoleAssignmentAudit> builder)
    {
        builder.Property(audit => audit.Id).UseIdentityAlwaysColumn();
        builder.Property(audit => audit.Role).HasMaxLength(256).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(audit => audit.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(audit => audit.TargetUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
