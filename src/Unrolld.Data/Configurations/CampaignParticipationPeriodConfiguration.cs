using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignParticipationPeriodConfiguration : IEntityTypeConfiguration<CampaignParticipationPeriod>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignParticipationPeriod> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.Property(period => period.StartCause).HasConversion<string>().HasMaxLength(32);
        builder.Property(period => period.EndCause).HasConversion<string>().HasMaxLength(32);
        builder.HasOne<User>().WithMany().HasForeignKey(period => period.StartedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(period => period.EndedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CampaignParticipant>().WithMany(participant => participant.Periods)
            .HasForeignKey(period => period.ParticipantId);
        builder.HasIndex(period => period.ParticipantId, "IX_CampaignParticipationPeriods_Open")
            .HasFilter("\"EndedAt\" IS NULL").IsUnique();
    }
}
