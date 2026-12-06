using Microsoft.EntityFrameworkCore;
using Unrolld.Data;

namespace Unrolld.IntegrationTests;

internal sealed class PostgresIndexSnapshot(DbContextOptions<PostgresIndexSnapshot> options) : DbContext(options)
{
    public static async Task<string[]> ReadAsync(AppDbContext db)
    {
        await using var schema = new PostgresIndexSnapshot(
            new DbContextOptionsBuilder<PostgresIndexSnapshot>()
                .UseNpgsql(db.Database.GetConnectionString()).Options);
        return await schema.Set<IndexDefinition>().AsNoTracking()
            .Where(index => index.TableName == "AspNetUsers" && index.SchemaName == "public")
            .OrderBy(index => index.Name).Select(index => index.Definition).ToArrayAsync();
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var index = modelBuilder.Entity<IndexDefinition>();
        index.HasNoKey().ToView("pg_indexes", "pg_catalog");
        index.Property(value => value.Name).HasColumnName("indexname");
        index.Property(value => value.TableName).HasColumnName("tablename");
        index.Property(value => value.SchemaName).HasColumnName("schemaname");
        index.Property(value => value.Definition).HasColumnName("indexdef");
    }

    private sealed class IndexDefinition
    {
        public string Name { get; set; } = "";
        public string TableName { get; set; } = "";
        public string SchemaName { get; set; } = "";
        public string Definition { get; set; } = "";
    }
}
