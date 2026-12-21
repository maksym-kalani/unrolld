using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public static class SoftDeleteConfiguration
{
    public const string FilterName = "SoftDelete";

    public static void ConfigureSoftDelete<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class, ISoftDeletable
    {
        builder.Property(entity => entity.DeletedAt)
            .HasColumnName("deleted_at")
            .IsConcurrencyToken();
        builder.HasQueryFilter(FilterName, entity => entity.DeletedAt == null);
    }
}
