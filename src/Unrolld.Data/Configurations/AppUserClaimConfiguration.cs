using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class AppUserClaimConfiguration : IEntityTypeConfiguration<AppUserClaim>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AppUserClaim> builder) =>
        builder.Property(claim => claim.Id).UseIdentityAlwaysColumn();
}
