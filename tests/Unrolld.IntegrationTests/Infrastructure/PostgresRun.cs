using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Unrolld.Data;

namespace Unrolld.IntegrationTests.Infrastructure;

internal sealed class PostgresRun : IAsyncDisposable
{
    private const string TemplateName = "clean_template";
    private const int MaximumSocketPathBytes = 107;
    private static PostgresRun? s_current;
    private readonly string _dataDirectory;

    public PostgresRun(string? rootDirectory = null)
    {
        RootDirectory = rootDirectory ?? Path.Combine(Path.GetTempPath(), $"uit-{Guid.NewGuid():N}");
        _dataDirectory = Path.Combine(RootDirectory, "data");
    }

    public static PostgresRun Current => s_current
        ?? throw new InvalidOperationException("The PostgreSQL test-run lifecycle has not been initialized.");

    public string RootDirectory { get; }

    public bool PreserveDiagnostics { get; set; }

    public Func<Task>? AfterStart { get; set; }

    public static AppDbContext CreateDbContext(string connectionString) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).Options);

    public string ConnectionString(string databaseName) => new NpgsqlConnectionStringBuilder
    {
        Host = RootDirectory,
        Port = 5432,
        Database = databaseName,
        Username = "test_owner",
        Pooling = false,
        Timeout = 5,
        CommandTimeout = 30,
        IncludeErrorDetail = false
    }.ConnectionString;

    public Task InitializeAsync() => InitializeCoreAsync(publish: true);

    public Task InitializeIsolatedAsync() => InitializeCoreAsync(publish: false);

    private async Task InitializeCoreAsync(bool publish)
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("Integration tests require Linux and PostgreSQL 16 in PATH.");
        }

        string socketPath = Path.Combine(RootDirectory, ".s.PGSQL.5432");
        if (Encoding.UTF8.GetByteCount(socketPath) > MaximumSocketPathBytes)
        {
            throw new InvalidOperationException(
                $"The PostgreSQL Unix socket path exceeds {MaximumSocketPathBytes} UTF-8 bytes. " +
                "Set TMPDIR to a shorter private directory before running integration tests.");
        }

        Directory.CreateDirectory(RootDirectory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            string version = await RunToolAsync("postgres", "--version");
            if (!version.Contains("(PostgreSQL) 16.", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Integration tests require PostgreSQL 16.");
            }

            await RunToolAsync("initdb", "--version");
            await RunToolAsync("pg_ctl", "--version");
            await RunToolAsync("initdb", "-D", _dataDirectory, "-U", "test_owner",
                "--auth-local=trust", "--auth-host=reject", "--encoding=UTF8", "--no-locale");
            string socketDirectory = RootDirectory.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("'", "''", StringComparison.Ordinal);
            await File.AppendAllTextAsync(Path.Combine(_dataDirectory, "postgresql.conf"),
                $"\nlisten_addresses = ''\nunix_socket_directories = '{socketDirectory}'\n" +
                "unix_socket_permissions = 0700\nport = 5432\n");
            await RunToolAsync("pg_ctl", "-D", _dataDirectory, "-l", Path.Combine(RootDirectory, "postgres.log"),
                "-w", "-t", "20", "start");
            if (AfterStart is { } callback)
                await callback();
            await ExecuteAsync($"CREATE DATABASE {TemplateName}");
            await using (var db = CreateDbContext(ConnectionString(TemplateName)))
            {
                await db.Database.MigrateAsync();
            }

            await ExecuteAsync($"ALTER DATABASE {TemplateName} WITH IS_TEMPLATE true ALLOW_CONNECTIONS false");
            if (publish)
                s_current = this;
        }
        catch
        {
            PreserveDiagnostics = true;
            throw;
        }
    }

    public Task CreateDatabaseAsync(string databaseName, bool empty = false) => ExecuteAsync(
        $"CREATE DATABASE {QuoteDatabaseName(databaseName)} TEMPLATE {(empty ? "template0" : TemplateName)}");

    public Task DropDatabaseAsync(string databaseName) => ExecuteAsync(
        $"DROP DATABASE IF EXISTS {QuoteDatabaseName(databaseName)} WITH (FORCE)");

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (ReferenceEquals(s_current, this))
            s_current = null;
        try
        {
            string pidFile = Path.Combine(_dataDirectory, "postmaster.pid");
            if (File.Exists(pidFile))
            {
                await RunToolAsync("pg_ctl", "-D", _dataDirectory, "-w", "-t", "15", "-m", "fast", "stop");
                if (File.Exists(pidFile))
                {
                    throw new InvalidOperationException(
                        $"PostgreSQL shutdown did not remove its PID file. Diagnostics: {RootDirectory}");
                }
            }
        }
        catch
        {
            PreserveDiagnostics = true;
            throw;
        }
        finally
        {
            if (PreserveDiagnostics)
            {
                await Console.Error.WriteLineAsync($"PostgreSQL test diagnostics retained at {RootDirectory}");
            }
            else if (Directory.Exists(RootDirectory))
            {
                Directory.Delete(RootDirectory, recursive: true);
            }
        }
    }

    private static string QuoteDatabaseName(string databaseName)
    {
        using var builder = new NpgsqlCommandBuilder();
        return builder.QuoteIdentifier(databaseName);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString("postgres"));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string> RunToolAsync(string executable, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                $"Cannot start {executable}. Run integration tests in the project devenv shell.", exception);
        }

        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        try
        {
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            throw new TimeoutException($"{executable} exceeded 30 seconds. Diagnostics: {RootDirectory}");
        }
        finally
        {
            await File.AppendAllTextAsync(Path.Combine(RootDirectory, $"{executable}.log"),
                await output + await error);
        }

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{executable} exited with code {process.ExitCode}. Diagnostics: {RootDirectory}");
        }

        return await output;
    }
}
