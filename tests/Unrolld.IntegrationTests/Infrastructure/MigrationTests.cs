using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class MigrationTests : IntegrationTestBase
{
    [Fact]
    public async Task Startup_OnClonedTemplate_PreservesMigrationHistoryAndSeedsAcrossRestart()
    {
        // Arrange
        await using var baseline = Environment.CreateDbContext();
        var seed = await baseline.Users.AsNoTracking().SingleAsync();
        var roles = await baseline.Roles.AsNoTracking().OrderBy(x => x.Id).ToListAsync();
        var migrations = (await baseline.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Equal(23, migrations.Length);
        Assert.EndsWith("_AddStoredFilesAndDropCoverImageUrl", migrations[^10], StringComparison.Ordinal);
        Assert.EndsWith("_AddGameSystemLinks", migrations[^9], StringComparison.Ordinal);
        Assert.EndsWith("_AddGameSystemTags", migrations[^8], StringComparison.Ordinal);
        Assert.EndsWith("_AddUserProfileLinks", migrations[^7], StringComparison.Ordinal);
        Assert.EndsWith("_AddUserFavoriteGameSystems", migrations[^6], StringComparison.Ordinal);
        Assert.EndsWith("_RenameGameSystemReviewsToReviews", migrations[^5], StringComparison.Ordinal);
        Assert.EndsWith("_RenameGameSystemsToGames", migrations[^4], StringComparison.Ordinal);
        Assert.EndsWith("_AddNotifications", migrations[^3], StringComparison.Ordinal);
        Assert.EndsWith("_AddUserFollows", migrations[^2], StringComparison.Ordinal);
        Assert.EndsWith("_RenameNotificationKindsToCampaign", migrations[^1], StringComparison.Ordinal);
        Assert.Empty(await baseline.Database.GetPendingMigrationsAsync());
        Assert.Equal(3, roles.Count);
        Assert.Single(await baseline.UserRoles.AsNoTracking().ToListAsync());

        // Act
        await Environment.RestartAsync();
        using var client = Environment.CreateClient();
        using var response = await client.GetAsync("/api/games");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync();
        Assert.Equal(seed.Id, after.Id);
        Assert.Equal(seed.UserName, after.UserName);
        Assert.Equal(seed.Email, after.Email);
        Assert.True(seed.PasswordHash == after.PasswordHash);
        Assert.True(seed.SecurityStamp == after.SecurityStamp);
        Assert.Equal(seed.CreatedAt, after.CreatedAt);
        Assert.Equal(roles.Select(x => x.Name), await db.Roles.AsNoTracking().OrderBy(x => x.Id).Select(x => x.Name).ToListAsync());
        Assert.Equal(migrations, await db.Database.GetAppliedMigrationsAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().ToListAsync());
    }
}

public sealed class EmptyDatabaseStartupTests : IntegrationTestBase
{
    private bool _verifiedEmpty;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
            Assert.Equal(23, (await db.Database.GetPendingMigrationsAsync()).Count());
            _verifiedEmpty = true;
        };
    }

    [Fact]
    public async Task Startup_OnDedicatedEmptyDatabase_AppliesEveryProductionMigrationAndSeed()
    {
        // Arrange
        Assert.True(_verifiedEmpty);
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.GetAsync("/api/games");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(23, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Single(await db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(3, await db.Roles.CountAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().ToListAsync());
        Assert.Empty(await db.Games.AsNoTracking().ToListAsync());
        Assert.False(await db.Notifications.AnyAsync());
        Assert.False(await db.UserFollows.AnyAsync());
    }
}

public sealed class ReviewUpgradeTests : IntegrationTestBase
{
    private readonly Guid _systemId = Guid.NewGuid();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync("20261221202550_AddGameSystemSoftDelete");
            Assert.Equal(11, (await db.Database.GetPendingMigrationsAsync()).Count());
            await using var priorCatalog = new CatalogWithCoverReferencesContext(
                new DbContextOptionsBuilder<CatalogWithCoverReferencesContext>()
                    .UseNpgsql(db.Database.GetDbConnection()).Options);
            var entry = priorCatalog.Add(new Game { Id = _systemId, Name = "Existing", CreatedAt = DateTime.UnixEpoch });
            entry.Property("CoverImageUrl").CurrentValue = "legacy-cover-reference";
            await priorCatalog.SaveChangesAsync();
            Assert.Equal("legacy-cover-reference", await priorCatalog.Set<Game>()
                .Select(x => EF.Property<string>(x, "CoverImageUrl")).SingleAsync());
        };
    }

    [Fact]
    public async Task Startup_OnPreviousCatalogSchema_DropsCoverReferencesWithoutCreatingAttachments()
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await client.GetAsync($"/api/reviews?gameId={_systemId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var system = await db.Games.AsNoTracking().SingleAsync();
        Assert.Equal((_systemId, "Existing", DateTime.UnixEpoch), (system.Id, system.Name, system.CreatedAt));
        Assert.Empty(await db.Reviews.AsNoTracking().ToListAsync());
        Assert.Empty(await db.StoredFiles.AsNoTracking().ToListAsync());
        await db.Database.OpenConnectionAsync();
        var columns = await db.Database.GetDbConnection()
            .GetSchemaAsync("Columns", [null, "public", "Games", "CoverImageUrl"]);
        Assert.Empty(columns.Rows);
    }

}

public sealed class StoredFileUpgradeTests : IntegrationTestBase
{
    private readonly Guid _systemId = Guid.NewGuid();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync("20261221215322_AddGameSystemReviews");
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
            Assert.Equal(10, pending.Length);
            Assert.EndsWith("_AddStoredFilesAndDropCoverImageUrl", pending[0], StringComparison.Ordinal);
            Assert.EndsWith("_AddGameSystemLinks", pending[1], StringComparison.Ordinal);
            Assert.EndsWith("_AddGameSystemTags", pending[2], StringComparison.Ordinal);
            Assert.EndsWith("_AddUserProfileLinks", pending[3], StringComparison.Ordinal);
            Assert.EndsWith("_AddUserFavoriteGameSystems", pending[4], StringComparison.Ordinal);
            Assert.EndsWith("_RenameGameSystemReviewsToReviews", pending[5], StringComparison.Ordinal);
            Assert.EndsWith("_RenameGameSystemsToGames", pending[6], StringComparison.Ordinal);
            Assert.EndsWith("_AddNotifications", pending[7], StringComparison.Ordinal);
            Assert.EndsWith("_AddUserFollows", pending[8], StringComparison.Ordinal);
            Assert.EndsWith("_RenameNotificationKindsToCampaign", pending[9], StringComparison.Ordinal);
            await using var priorCatalog = new CatalogWithCoverReferencesContext(
                new DbContextOptionsBuilder<CatalogWithCoverReferencesContext>()
                    .UseNpgsql(db.Database.GetDbConnection()).Options);
            var entry = priorCatalog.Add(new Game
            {
                Id = _systemId,
                Name = "Legacy",
                Description = new string('d', 2000),
                CreatedAt = DateTime.UnixEpoch
            });
            entry.Property("CoverImageUrl").CurrentValue = "released-cover-reference";
            await priorCatalog.SaveChangesAsync();
            Assert.Equal("released-cover-reference", await priorCatalog.Set<Game>()
                .Select(x => EF.Property<string>(x, "CoverImageUrl")).SingleAsync());
        };
    }

    [Fact]
    public async Task Startup_OnReleasedSchema_AppliesNewMigrationsWithoutBackfill()
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await client.GetAsync($"/api/games/{_systemId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var system = await db.Games.AsNoTracking().Include(x => x.Links).SingleAsync();
        Assert.Equal((_systemId, "Legacy", DateTime.UnixEpoch), (system.Id, system.Name, system.CreatedAt));
        Assert.Equal(new string('d', 2000), system.Description);
        Assert.Empty(system.Links);
        Assert.False(await db.GameLinks.AnyAsync());
        Assert.Null(system.ArtworkId);
        Assert.Null(system.LogoId);
        Assert.False(await db.Users.AnyAsync(x => x.ProfilePictureId != null));
        Assert.False(await db.StoredFiles.AnyAsync());
        await db.Database.OpenConnectionAsync();
        var columns = await db.Database.GetDbConnection()
            .GetSchemaAsync("Columns", [null, "public", "Games", "CoverImageUrl"]);
        Assert.Empty(columns.Rows);
    }
}

public sealed class GameLinksUpgradeTests : IntegrationTestBase
{
    private readonly Guid _systemId = Guid.NewGuid();
    private readonly Guid _fileId = Guid.NewGuid();
    private readonly Guid _reviewId = Guid.NewGuid();
    private string _authorId = default!;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync("20261223193519_AddStoredFilesAndDropCoverImageUrl");
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
            Assert.Equal(9, pending.Length);
            Assert.EndsWith("_AddGameSystemLinks", pending[0], StringComparison.Ordinal);
            Assert.EndsWith("_AddGameSystemTags", pending[1], StringComparison.Ordinal);
            Assert.EndsWith("_AddUserProfileLinks", pending[2], StringComparison.Ordinal);
            Assert.EndsWith("_AddUserFavoriteGameSystems", pending[3], StringComparison.Ordinal);
            Assert.EndsWith("_RenameGameSystemReviewsToReviews", pending[4], StringComparison.Ordinal);
            Assert.EndsWith("_RenameGameSystemsToGames", pending[5], StringComparison.Ordinal);
            Assert.EndsWith("_AddNotifications", pending[6], StringComparison.Ordinal);
            Assert.EndsWith("_AddUserFollows", pending[7], StringComparison.Ordinal);
            Assert.EndsWith("_RenameNotificationKindsToCampaign", pending[8], StringComparison.Ordinal);
            var user = await db.Users.AsNoTracking().SingleAsync();
            _authorId = user.Id;
            var createdAt = DateTime.UnixEpoch;
            await using var priorCatalog = new PriorGameCatalogContext(
                new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(db.Database.GetDbConnection()).Options);
            priorCatalog.Games.Add(new Game
            {
                Id = _systemId,
                Name = "Legacy",
                Description = new string('d', 2000),
                CreatedAt = createdAt,
                DeletedAt = new DateTime(2025, 2, 3, 4, 5, 6, DateTimeKind.Utc),
                LogoId = _fileId,
            });
            priorCatalog.StoredFiles.Add(new StoredFile
            {
                Id = _fileId,
                Kind = StoredFileKind.Picture,
                UploaderId = user.Id,
                BlobKey = Guid.NewGuid(),
                FileName = "legacy.png",
                MediaType = "image/png",
                Size = 42,
                CreatedAt = createdAt,
            });
            await priorCatalog.SaveChangesAsync();
            await using var priorReviews = new PriorReviewContext(
                new DbContextOptionsBuilder<PriorReviewContext>().UseNpgsql(db.Database.GetDbConnection()).Options);
            priorReviews.Reviews.Add(new Review
            {
                Id = _reviewId,
                GameId = _systemId,
                AuthorId = user.Id,
                Rating = 4,
                Text = "Retained review",
                CreatedAt = createdAt,
            });
            await priorReviews.SaveChangesAsync();
        };
    }

    [Fact]
    public async Task Startup_OnExactPreviousSchema_PreservesRowsAndCreatesNoLinks()
    {
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");

        using var response = await client.GetAsync("/api/games?State=Deleted");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var system = await db.Games.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().Include(x => x.Links).SingleAsync();
        Assert.Equal((_systemId, "Legacy", DateTime.UnixEpoch), (system.Id, system.Name, system.CreatedAt));
        Assert.Equal(new string('d', 2000), system.Description);
        Assert.Equal(new DateTime(2025, 2, 3, 4, 5, 6, DateTimeKind.Utc), system.DeletedAt);
        Assert.Empty(system.Links);
        Assert.False(await db.GameLinks.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AnyAsync());
        Assert.Equal(_fileId, system.LogoId);
        Assert.Null(system.ArtworkId);
        var storedFile = Assert.Single(await db.StoredFiles.AsNoTracking().ToListAsync());
        Assert.Equal(_fileId, storedFile.Id);
        Assert.Equal((StoredFileKind.Picture, "legacy.png", "image/png", 42L),
            (storedFile.Kind, storedFile.FileName, storedFile.MediaType, storedFile.Size));
        var review = Assert.Single(await db.Reviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().ToListAsync());
        Assert.Equal((_reviewId, _systemId, _authorId, "Retained review", 4, DateTime.UnixEpoch),
            (review.Id, review.GameId, review.AuthorId, review.Text, review.Rating, review.CreatedAt));
    }
}

public sealed class ProfileFavoritesUpgradeTests : IntegrationTestBase
{
    private readonly Guid _systemId = Guid.NewGuid();
    private readonly Guid _linkId = Guid.NewGuid();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync("20261224155221_AddUserProfileLinks");
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
            Assert.Equal(6, pending.Length);
            Assert.EndsWith("_AddUserFavoriteGameSystems", pending[0], StringComparison.Ordinal);
            Assert.EndsWith("_RenameGameSystemReviewsToReviews", pending[1], StringComparison.Ordinal);
            Assert.EndsWith("_RenameGameSystemsToGames", pending[2], StringComparison.Ordinal);
            Assert.EndsWith("_AddNotifications", pending[3], StringComparison.Ordinal);
            Assert.EndsWith("_AddUserFollows", pending[4], StringComparison.Ordinal);
            Assert.EndsWith("_RenameNotificationKindsToCampaign", pending[5], StringComparison.Ordinal);
            var user = await db.Users.AsNoTracking().SingleAsync();
            await using var priorCatalog = new PriorGameCatalogContext(
                new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(db.Database.GetDbConnection()).Options);
            priorCatalog.UserProfileLinks.Add(new UserProfileLink { Id = _linkId, UserId = user.Id, Label = "Profile", Url = "https://example.test" });
            priorCatalog.Games.Add(new Game { Id = _systemId, Name = "Existing", CreatedAt = DateTime.UnixEpoch });
            await priorCatalog.SaveChangesAsync();
        };
    }

    [Fact]
    public async Task Startup_OnPreviousProfileSchema_PreservesProfileAndCatalogData()
    {
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Empty(await db.UserFavoriteGames.AsNoTracking().ToListAsync());
        Assert.Equal(_linkId, (await db.UserProfileLinks.AsNoTracking().SingleAsync()).Id);
        Assert.Equal(_systemId, (await db.Games.AsNoTracking().SingleAsync()).Id);
    }
}

internal sealed class PriorReviewContext(DbContextOptions<PriorReviewContext> options) : DbContext(options)
{
    public DbSet<Review> Reviews => Set<Review>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var review = modelBuilder.Entity<Review>();
        review.ToTable("GameSystemReviews");
        review.Property(item => item.GameId).HasColumnName("GameSystemId");
        review.HasKey(item => item.Id);
        review.Ignore(item => item.Game);
        review.Ignore(item => item.Author);
        review.Property(item => item.Version).IsRowVersion();
    }
}

internal sealed class PriorGameCatalogContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
{
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<Game>().ToTable("GameSystems");
        builder.Entity<GameLink>().ToTable("GameSystemLinks").Property(item => item.GameId).HasColumnName("GameSystemId");
        builder.Entity<GameTag>().ToTable("GameSystemTags").Property(item => item.GameId).HasColumnName("GameSystemId");
        builder.Entity<UserFavoriteGame>().ToTable("UserFavoriteGameSystems")
            .Property(item => item.GameId).HasColumnName("GameSystemId");
        builder.Entity<StoredFile>().Property(item => item.GameId).HasColumnName("GameSystemId");
        builder.Entity<Review>().Property(item => item.GameId).HasColumnName("GameSystemId");
    }
}

internal sealed class CatalogWithCoverReferencesContext(DbContextOptions<CatalogWithCoverReferencesContext> options)
    : DbContext(options)
{
    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var system = modelBuilder.Entity<Game>().ToTable("GameSystems");
        system.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        system.Ignore(x => x.LogoId);
        system.Ignore(x => x.ArtworkId);
        system.Ignore(x => x.Links);
        system.Ignore(x => x.Tags);
        system.Property<string>("CoverImageUrl");
    }
}

public sealed class UpgradeStartupTests : IntegrationTestBase
{
    private bool _verifiedPriorSchema;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            await db.GetService<IMigrator>().MigrateAsync("20260417164642_AddIdentityAndRefreshTokens");
            Assert.Equal(4, (await db.Database.GetAppliedMigrationsAsync()).Count());
            _verifiedPriorSchema = true;
        };
    }

    [Fact]
    public async Task Startup_OnPriorProductionSchema_UpgradesAndSeedsWithoutSeparateMigrationStep()
    {
        // Arrange
        Assert.True(_verifiedPriorSchema);
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.GetAsync("/api/games");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(23, (await db.Database.GetAppliedMigrationsAsync()).Count());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Single(await db.Users.AsNoTracking().ToListAsync());
        Assert.Equal(3, await db.Roles.CountAsync());
    }
}
