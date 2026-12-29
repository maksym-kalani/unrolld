using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Unrolld.Data.Configurations;

public sealed class RoleConfiguration : IEntityTypeConfiguration<IdentityRole<long>>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<IdentityRole<long>> builder) =>
        builder.Property(role => role.Id).UseIdentityAlwaysColumn();
}
