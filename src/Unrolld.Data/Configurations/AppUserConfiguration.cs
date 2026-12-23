using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AppUser> builder) =>
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.ProfilePictureId).OnDelete(DeleteBehavior.Restrict);
}
