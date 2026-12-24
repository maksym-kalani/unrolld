using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public class GameSystemReviewConfiguration : IEntityTypeConfiguration<GameSystemReview>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameSystemReview> builder)
    {
        builder.HasKey(review => review.Id);
        builder.HasQueryFilter(SoftDeleteConfiguration.FilterName, review => review.GameSystem.DeletedAt == null);
        builder.Property(review => review.Text).HasMaxLength(2000).IsRequired();
        builder.Property(review => review.AuthorId).IsRequired();
        builder.Property(review => review.Version).IsRowVersion();
        builder.HasIndex(review => new { review.GameSystemId, review.AuthorId }).IsUnique();
        builder.HasOne(review => review.GameSystem).WithMany().HasForeignKey(review => review.GameSystemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(review => review.Author).WithMany().HasForeignKey(review => review.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
