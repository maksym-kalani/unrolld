using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<StoredFile> builder)
    {
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        builder.Property(x => x.MediaType).HasMaxLength(100).IsRequired();
        builder.Property(x => x.BlobKey).IsConcurrencyToken();
        builder.HasIndex(x => x.BlobKey).IsUnique();
        builder.HasOne<GameSystem>().WithMany().HasForeignKey(x => x.GameSystemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UploaderId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table => table.HasCheckConstraint("CK_StoredFiles_ParentKind",
            "(\"Kind\" = 'Picture' AND \"GameSystemId\" IS NULL) OR (\"Kind\" = 'Attachment' AND \"GameSystemId\" IS NOT NULL)"));
    }
}
