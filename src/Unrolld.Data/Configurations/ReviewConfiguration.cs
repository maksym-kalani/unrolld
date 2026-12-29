using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.Property(entity => entity.Id).UseIdentityAlwaysColumn();
        builder.HasKey(review => review.Id);
        builder.HasQueryFilter(QueryFilterNames.SoftDelete, review => review.Game.DeletedAt == null);
        builder.Property(review => review.Text).HasMaxLength(2000).IsRequired();
        builder.Property(review => review.AuthorId).IsRequired();
        builder.Property(review => review.Version).IsRowVersion();
        builder.HasIndex(review => new { review.GameId, review.AuthorId }).IsUnique();
        builder.HasOne(review => review.Game).WithMany().HasForeignKey(review => review.GameId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(review => review.Author).WithMany().HasForeignKey(review => review.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
