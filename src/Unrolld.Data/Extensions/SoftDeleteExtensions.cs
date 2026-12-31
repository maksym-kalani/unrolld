using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Extensions;

public static class SoftDeleteExtensions
{
    public static void ConfigureSoftDelete<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class, ISoftDeletable
    {
        builder.Property(entity => entity.DeletedAt)
            .HasColumnName("deleted_at")
            .IsConcurrencyToken();
        builder.HasQueryFilter(QueryFilterNames.SoftDelete, entity => entity.DeletedAt == null);
    }
}
