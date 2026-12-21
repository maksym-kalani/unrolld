using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Unrolld.Data.Entities;

namespace Unrolld.Data.Configurations;

public sealed class GameSystemConfiguration : IEntityTypeConfiguration<GameSystem>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<GameSystem> builder) => builder.ConfigureSoftDelete();
}
