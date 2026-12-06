using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class AdminAvailabilityConfiguration : IEntityTypeConfiguration<AdminAvailability>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AdminAvailability> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Revision).IsConcurrencyToken();
    }
}
