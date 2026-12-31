using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignMasterAssignmentConfiguration : IEntityTypeConfiguration<CampaignMasterAssignment>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignMasterAssignment> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.Property(assignment => assignment.StartCause).HasConversion<string>().HasMaxLength(32);
        builder.HasOne<User>().WithMany().HasForeignKey(assignment => assignment.StartedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(assignment => assignment.EndedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(assignment => assignment.PreviousAssignment).WithMany()
            .HasForeignKey(assignment => new { assignment.CampaignId, assignment.PreviousAssignmentId })
            .HasPrincipalKey(assignment => new { assignment.CampaignId, assignment.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Campaign>().WithMany(campaign => campaign.MasterAssignments)
            .HasForeignKey(assignment => assignment.CampaignId);
        builder.HasOne<CampaignParticipant>().WithMany()
            .HasForeignKey(assignment => new { assignment.CampaignId, assignment.UserId })
            .HasPrincipalKey(participant => new { participant.CampaignId, participant.UserId });
        builder.HasIndex(assignment => assignment.CampaignId, "IX_CampaignMasterAssignments_Open")
            .HasFilter("\"EndedAt\" IS NULL").IsUnique();
    }
}
