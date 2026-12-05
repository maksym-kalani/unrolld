using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class FoundationTests : IntegrationTestBase
{
    [Fact]
    public void Initialize_OnPrivateResources_RestrictsDirectoryPermissions()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Integration tests require Linux.");
        string root = PostgresRun.Current.RootDirectory;
        string[] directories = [Environment.KeyDirectory, Path.Combine(root, "data")];

        // Act & Assert
        Assert.NotEmpty(directories);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(root));
        foreach (string directory in directories)
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                File.GetUnixFileMode(directory));
        }
    }

    [Fact]
    public async Task Initialize_OnIndependentHosts_UsesDynamicLoopbackAndIsolatedDatabaseAndKeys()
    {
        // Arrange
        await using var other = new IntegrationEnvironment();
        await other.InitializeAsync();
        using var left = Environment.CreateClient();
        using var right = other.CreateClient();
        Assert.NotNull(left.BaseAddress);
        Assert.NotNull(right.BaseAddress);

        // Act
        var actor = await Environment.CreateActorAsync("User");
        using var response = await right.GetAsync("/api/game-systems");

        // Assert
        Assert.True(left.BaseAddress.IsLoopback);
        Assert.True(right.BaseAddress.IsLoopback);
        Assert.NotEqual(left.BaseAddress.Port, right.BaseAddress.Port);
        Assert.NotEqual(Environment.KeyDirectory, other.KeyDirectory);
        await HttpAssert.ProblemAsync(response, System.Net.HttpStatusCode.Unauthorized);
        await using var db = other.CreateDbContext();
        Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.Id == actor.Id));
    }

    [Fact]
    public async Task Initialize_OnPreparedTemplate_RejectsConnectionsToImmutableDatabase()
    {
        // Arrange
        using var connection = new Npgsql.NpgsqlConnection(PostgresRun.Current.ConnectionString("clean_template"));

        // Act
        var failure = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.OpenAsync());

        // Assert
        Assert.Equal(Npgsql.PostgresErrorCodes.ObjectNotInPrerequisiteState, failure.SqlState);
        await using var db = Environment.CreateDbContext();
        Assert.Single(await db.Users.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Initialize_OnOverlongUtf8SocketPath_FailsBeforeCreatingResources()
    {
        // Arrange
        string path = Path.Combine(Path.GetTempPath(), new string('ж', 70));
        await using var run = new PostgresRun(path);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(run.InitializeIsolatedAsync);

        // Assert
        Assert.Contains("UTF-8", exception.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(path));
    }

    [Fact]
    public async Task Initialize_OnQuotedUnicodePath_StartsPrivateSocketClusterAndStopsCleanly()
    {
        // Arrange
        string path = Path.Combine(Path.GetTempPath(), "pg'ж-" + Guid.NewGuid().ToString("N"));
        var run = new PostgresRun(path);

        // Act
        try
        {
            await run.InitializeIsolatedAsync();
            using var connection = new Npgsql.NpgsqlConnection(run.ConnectionString("postgres"));
            await connection.OpenAsync();
            Assert.Equal(System.Data.ConnectionState.Open, connection.State);
            string config = await File.ReadAllTextAsync(Path.Combine(path, "data", "postgresql.conf"));
            Assert.Contains("listen_addresses = ''", config, StringComparison.Ordinal);
            string[] runtime = await File.ReadAllLinesAsync(Path.Combine(path, "data", "postmaster.pid"));
            Assert.Equal(path, runtime[4]);
            Assert.Equal("", runtime[5]);
            Assert.True(File.Exists(Path.Combine(path, ".s.PGSQL.5432")));
        }
        finally
        {
            await run.DisposeAsync();
        }

        // Assert
        Assert.False(Directory.Exists(path));
        Assert.NotNull(PostgresRun.Current);
    }

    [Fact]
    public async Task Initialize_OnFailureAfterPostgresStart_AwaitedCleanupStopsProcess()
    {
        // Arrange
        var run = new PostgresRun { AfterStart = () => throw new InvalidOperationException("injected-template-preparation-failure") };
        string path = run.RootDirectory;

        // Act
        try
        {
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(run.InitializeIsolatedAsync);
            Assert.Equal("injected-template-preparation-failure", failure.Message);
            Assert.True(File.Exists(Path.Combine(path, "data", "postmaster.pid")));
        }
        finally
        {
            await run.DisposeAsync();
        }

        // Assert
        Assert.False(File.Exists(Path.Combine(path, "data", "postmaster.pid")));
        Assert.False(File.Exists(Path.Combine(path, ".s.PGSQL.5432")));
        Directory.Delete(path, recursive: true);
        Assert.NotNull(PostgresRun.Current);
    }

    [Fact]
    public async Task Initialize_OnHostStartupFailure_RemovesCloneAndKeyDirectory()
    {
        // Arrange
        var environment = new IntegrationEnvironment();
        environment.Settings["Jwt:Key"] = "";
        string? keys = null;
        string? connectionString = null;
        environment.PrepareDatabase = db =>
        {
            keys = environment.KeyDirectory;
            connectionString = db.Database.GetConnectionString();
            return Task.CompletedTask;
        };

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(environment.InitializeAsync);
        await environment.DisposeAsync();

        // Assert
        Assert.NotNull(keys);
        Assert.False(Directory.Exists(keys));
        using var connection = new Npgsql.NpgsqlConnection(connectionString);
        var failure = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.OpenAsync());
        Assert.Equal(Npgsql.PostgresErrorCodes.InvalidCatalogName, failure.SqlState);
    }
}
