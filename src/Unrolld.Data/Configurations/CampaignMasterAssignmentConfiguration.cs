using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignMasterAssignmentConfiguration : IEntityTypeConfiguration<CampaignMasterAssignment>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignMasterAssignment> builder)
    {
        builder.HasOne<Campaign>().WithMany(campaign => campaign.MasterAssignments)
            .HasForeignKey(assignment => assignment.CampaignId);
        builder.HasOne<CampaignParticipant>().WithMany()
            .HasForeignKey(assignment => new { assignment.CampaignId, assignment.UserId })
            .HasPrincipalKey(participant => new { participant.CampaignId, participant.UserId });
        builder.HasIndex(assignment => assignment.CampaignId, "IX_CampaignMasterAssignments_Open")
            .HasFilter("\"EndedAt\" IS NULL").IsUnique();
    }
}
