using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.IntegrationTests;

internal sealed class IntegrationEnvironment : IAsyncDisposable
{
    private readonly string _databaseName = $"test_{Guid.NewGuid():N}";
    private ApiFactory? _factory;
    private PostgresRun? _postgres;
    private string? _keyDirectory;
    private string? _fileDirectory;

    public Dictionary<string, string?> Settings { get; } = new()
    {
        ["environment"] = "Production",
        ["urls"] = "http://127.0.0.1:0",
        ["Jwt:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
        ["Jwt:Issuer"] = Guid.NewGuid().ToString("N"),
        ["Jwt:Audience"] = Guid.NewGuid().ToString("N")
    };

    public bool EmptyDatabase { get; set; }

    public List<IInterceptor> Interceptors { get; } = [];

    public LogCapture Logs { get; } = new();

    public Action<IServiceCollection>? ConfigureServices { get; set; }

    public Func<AppDbContext, Task>? PrepareDatabase { get; set; }

    public IServiceProvider Services => (_factory
        ?? throw new InvalidOperationException("The API is not initialized.")).Services;

    public string KeyDirectory => _keyDirectory
        ?? throw new InvalidOperationException("The key directory is not initialized.");

    public async Task InitializeAsync()
    {
        _postgres = PostgresRun.Current;
        try
        {
            await _postgres.CreateDatabaseAsync(_databaseName, EmptyDatabase);
            _keyDirectory = Path.Combine(_postgres.RootDirectory, _databaseName);
            if (OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Integration tests require Linux.");
            _fileDirectory = Path.Combine(_postgres.RootDirectory, _databaseName + "-files");
            Directory.CreateDirectory(_fileDirectory,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Settings["FileStorage:RootPath"] = _fileDirectory;
            Directory.CreateDirectory(_keyDirectory,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Settings["ConnectionStrings:DefaultConnection"] = _postgres.ConnectionString(_databaseName);
            if (PrepareDatabase is { } prepare)
            {
                await using var db = CreateDbContext();
                await prepare(db);
            }
            StartHost();
        }
        catch (Exception initializationException)
        {
            _postgres.PreserveDiagnostics = true;
            try
            {
                await DisposeAsync();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException("Test setup and cleanup failed.",
                    initializationException, cleanupException);
            }

            throw;
        }
    }

    public AppDbContext CreateDbContext() => PostgresRun.CreateDbContext(
        (_postgres ?? throw new InvalidOperationException("The test environment is not initialized."))
        .ConnectionString(_databaseName));

    public HttpClient CreateClient()
    {
        var factory = _factory ?? throw new InvalidOperationException("The API is not initialized.");
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = factory.ClientOptions.BaseAddress,
            AllowAutoRedirect = false,
            HandleCookies = false
        });
        client.Timeout = TimeSpan.FromSeconds(30);
        return client;
    }

    public HttpClient CreateClient(IPAddress localAddress)
    {
        using var client = CreateClient();
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (context, ct) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    socket.Bind(new IPEndPoint(localAddress, 0));
                    await socket.ConnectAsync(context.DnsEndPoint, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
        return new HttpClient(handler) { BaseAddress = client.BaseAddress, Timeout = client.Timeout };
    }

    public async Task<HttpClient> CreateRoleClientAsync(string? role)
    {
        if (role is null)
            return CreateClient();
        string[] roles = role.Length == 0 ? [] : [role];
        return CreateBearerClient(await LoginAsync(await CreateActorAsync(roles)));
    }

    public async Task<HttpClient> CreateAuthenticatedClientAsync(string role)
    {
        var actor = await CreateActorAsync(role);
        var auth = await LoginAsync(actor);
        return CreateBearerClient(auth);
    }

    public async Task<TestActor> CreateActorAsync(params string[] roles)
    {
        string userName = $"actor_{Guid.NewGuid():N}";
        string password = $"Aa1!{Convert.ToHexString(RandomNumberGenerator.GetBytes(24))}";
        await using var scope = Services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser
        {
            UserName = userName,
            Email = $"{userName}@example.test",
            CreatedAt = DateTime.UtcNow
        };
        RequireIdentitySuccess(await manager.CreateAsync(user, password), "create actor");
        foreach (string role in roles)
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roleManager.RoleExistsAsync(role))
                RequireIdentitySuccess(await roleManager.CreateAsync(new IdentityRole(role)), "create actor role");
            RequireIdentitySuccess(await manager.AddToRoleAsync(user, role), "assign actor role");
        }
        return new TestActor(user.Id, userName, user.Email, password);
    }

    public async Task<AuthResponse> LoginAsync(TestActor actor)
    {
        using var loginClient = CreateClient();
        using var response = await loginClient.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"Actor login failed with HTTP {(int)response.StatusCode}.");
        }

        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        if (string.IsNullOrWhiteSpace(auth?.AccessToken))
        {
            throw new InvalidOperationException("Actor login did not return an access token.");
        }

        return auth;
    }

    public HttpClient CreateBearerClient(AuthResponse auth)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    public async Task WithIdentityAsync(Func<UserManager<AppUser>, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>());
    }

    public async Task RestartAsync()
    {
        if (_factory is not null)
            await _factory.DisposeAsync();
        _factory = null;
        StartHost();
    }

    private void StartHost()
    {
        _factory = new ApiFactory(Settings, KeyDirectory, services =>
        {
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(Interceptors));
            services.AddLogging(logging => logging.AddProvider(Logs));
            ConfigureServices?.Invoke(services);
        });
        _factory.UseKestrel(0);
        _factory.StartServer();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        List<Exception> failures = [];
        var factory = _factory;
        _factory = null;
        var postgres = _postgres;
        try
        {
            if (factory is not null)
            {
                await factory.DisposeAsync();
            }
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }

        try
        {
            if (postgres is not null)
            {
                await postgres.DropDatabaseAsync(_databaseName);
                _postgres = null;
            }
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }

        try
        {
            if (_keyDirectory is not null && Directory.Exists(_keyDirectory))
            {
                Directory.Delete(_keyDirectory, recursive: true);
                _keyDirectory = null;
            }
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }

        try
        {
            if (_fileDirectory is not null && Directory.Exists(_fileDirectory))
            {
                Directory.Delete(_fileDirectory, recursive: true);
                _fileDirectory = null;
            }
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }

        if (failures.Count > 0)
        {
            if (postgres is not null)
            {
                postgres.PreserveDiagnostics = true;
            }

            throw new AggregateException("Test environment cleanup failed.", failures);
        }
    }

    private static void RequireIdentitySuccess(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not {operation}: {string.Join(", ", result.Errors.Select(error => error.Code))}.");
        }
    }
}
