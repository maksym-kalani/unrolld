using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class CampaignCompletionConfiguration : IEntityTypeConfiguration<CampaignCompletion>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CampaignCompletion> builder)
    {
        builder.HasOne<Campaign>().WithMany(campaign => campaign.Completions)
            .HasForeignKey(completion => completion.CampaignId);
        builder.HasOne<User>().WithMany().HasForeignKey(completion => completion.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
