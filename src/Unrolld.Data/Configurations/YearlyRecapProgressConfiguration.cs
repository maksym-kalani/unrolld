using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class YearlyRecapProgressConfiguration : IEntityTypeConfiguration<YearlyRecapProgress>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<YearlyRecapProgress> builder) =>
        builder.Property(progress => progress.Id).UseIdentityAlwaysColumn();
}
