using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignSessionAbsenceConfiguration : IEntityTypeConfiguration<CampaignSessionAbsence>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignSessionAbsence> builder)
    {
        builder.HasKey(absence => new { absence.SessionId, absence.ParticipantId });
        builder.HasOne<CampaignSession>().WithMany(session => session.Absences).HasForeignKey(absence => absence.SessionId);
        builder.HasOne(absence => absence.Participant).WithMany().HasForeignKey(absence => absence.ParticipantId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
