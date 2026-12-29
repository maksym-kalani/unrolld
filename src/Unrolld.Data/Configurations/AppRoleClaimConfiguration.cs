using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class AppRoleClaimConfiguration : IEntityTypeConfiguration<AppRoleClaim>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AppRoleClaim> builder) =>
        builder.Property(claim => claim.Id).UseIdentityAlwaysColumn();
}
