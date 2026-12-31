using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignInvitationConfiguration : IEntityTypeConfiguration<CampaignInvitation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignInvitation> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.Property(invitation => invitation.Decision).HasConversion<string>().HasMaxLength(8);
        builder.Property(invitation => invitation.Version).IsRowVersion();
        builder.HasOne(invitation => invitation.Campaign).WithMany()
            .HasForeignKey(invitation => invitation.CampaignId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(invitation => invitation.SenderUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(invitation => invitation.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(invitation => new { invitation.CampaignId, invitation.RecipientUserId },
                "IX_CampaignInvitations_Pending")
            .HasFilter("\"Decision\" IS NULL").IsUnique();
        builder.HasIndex(invitation => new { invitation.RecipientUserId, invitation.CreatedAt, invitation.Id })
            .IsDescending(false, true, false).HasFilter("\"Decision\" IS NULL");
    }
}
