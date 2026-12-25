using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class ApiControlsTests : IntegrationTestBase
{
    private readonly QueryProbe _query = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_query);

    [Fact]
    public async Task Auth_OnEleventhRequest_RejectsImmediatelyAndIgnoresUntrustedForwarding()
    {
        // Arrange
        using var client = Environment.CreateClient();
        var request = new ForgotPasswordRequest { Email = Guid.NewGuid().ToString("N") + "@example.test" };
        for (int i = 0; i < 10; i++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "/api/auth/forgot-password") { Content = JsonContent.Create(request) };
            message.Headers.Add("X-Forwarded-For", $"192.0.2.{i + 1}");
            using var permitted = await client.SendAsync(message);
            Assert.Equal(HttpStatusCode.OK, permitted.StatusCode);
            Assert.True(permitted.Headers.CacheControl?.NoStore);
        }
        var stopwatch = Stopwatch.StartNew();

        // Act
        using var blockedMessage = new HttpRequestMessage(HttpMethod.Post, "/api/auth/forgot-password") { Content = JsonContent.Create(request) };
        blockedMessage.Headers.Add("X-Forwarded-For", "198.51.100.1");
        blockedMessage.Headers.Add("Forwarded", "for=198.51.100.1;proto=https");
        using var blocked = await client.SendAsync(blockedMessage);

        // Assert
        await HttpAssert.ProblemAsync(blocked, HttpStatusCode.TooManyRequests);
        Assert.True(blocked.Headers.CacheControl?.NoStore);
        Assert.InRange(stopwatch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
        using var otherIp = CreateBoundClient(client.BaseAddress!);
        using var independent = await otherIp.PostAsJsonAsync("/api/auth/forgot-password", request);
        Assert.Equal(HttpStatusCode.OK, independent.StatusCode);
        using var stillBlocked = await client.PostAsJsonAsync("/api/auth/forgot-password", request);
        await HttpAssert.ProblemAsync(stillBlocked, HttpStatusCode.TooManyRequests);
        Assert.True(stillBlocked.Headers.CacheControl?.NoStore);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Get_OnPersistenceException_ReturnsGenericProblemAndRetainsFullExceptionDiagnostics()
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        const string Marker = "injected-safe-diagnostic-marker";
        _query.BeforeRead = sql => sql.Contains("\"GameSystems\"", StringComparison.Ordinal)
            ? throw new InvalidOperationException(Marker, new IOException("inner-diagnostic-marker")) : Task.CompletedTask;

        // Act
        using var response = await client.GetAsync("/api/game-systems");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain(Marker, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var logged = Assert.Single(Environment.Logs.Entries, entry => entry.Exception?.Message == Marker
            && entry.Category.EndsWith("ExceptionHandlingMiddleware", StringComparison.Ordinal));
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Error, logged.Level);
        Assert.IsType<IOException>(logged.Exception!.InnerException);
        Assert.NotNull(logged.Exception.StackTrace);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.GameSystems.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Get_OnRealTokenWhoseAccountIsMissing_RejectsAcrossProtectedRoutes()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("Admin");
        var target = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id);
            Assert.NotNull(user);
            Assert.True((await manager.DeleteAsync(user)).Succeeded);
        });

        // Act
        using var history = await client.GetAsync("/api/bans");
        using var ban = await client.PostAsJsonAsync("/api/bans", new Unrolld.Business.Models.Bans.BanUserRequest { UserId = target.Id, Reason = "denied" });
        using var lift = await client.PostAsJsonAsync("/api/bans/unban", new Unrolld.Business.Models.Bans.UnbanUserRequest { UserId = target.Id });

        // Assert
        await HttpAssert.ProblemAsync(history, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(ban, HttpStatusCode.Unauthorized);
        await HttpAssert.ProblemAsync(lift, HttpStatusCode.Unauthorized);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.UserBans.AsNoTracking().ToListAsync());
        Assert.Null((await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id)).LockoutEnd);
    }

    [Theory]
    [InlineData("malformed-json")]
    [InlineData("invalid-password")]
    [InlineData("invalid-type")]
    [InlineData("unknown-route")]
    [InlineData("method-not-allowed")]
    [InlineData("unsupported-content-type")]
    public async Task Request_OnBindingValidationOrRoutingError_ReturnsSafeProblem(string category)
    {
        // Arrange
        using var client = Environment.CreateClient();
        var registration = Auth.AccountAccessTests.Registration();
        var method = category switch { "unknown-route" => HttpMethod.Get, "method-not-allowed" => HttpMethod.Patch, _ => HttpMethod.Post };
        using var request = new HttpRequestMessage(method,
            category == "unknown-route" ? "/api/no-such-route" : "/api/auth/register");
        string? submittedPassword = category switch
        {
            "malformed-json" => null,
            "invalid-type" or "unsupported-content-type" => registration.Password,
            _ => "invalid-secret-" + Guid.NewGuid().ToString("N")
        };
        request.Content = category switch
        {
            "malformed-json" => new StringContent("{invalid", System.Text.Encoding.UTF8, "application/json"),
            "invalid-type" => JsonContent.Create(new { UserName = 42, registration.Email, registration.Password }),
            "unsupported-content-type" => new StringContent(System.Text.Json.JsonSerializer.Serialize(registration), System.Text.Encoding.UTF8, "text/plain"),
            _ => JsonContent.Create(new RegisterRequest { UserName = registration.UserName, Email = registration.Email, Password = submittedPassword! })
        };

        // Act
        using var response = await client.SendAsync(request);

        // Assert
        var expected = category switch
        {
            "unknown-route" => HttpStatusCode.NotFound,
            "method-not-allowed" => HttpStatusCode.MethodNotAllowed,
            "unsupported-content-type" => HttpStatusCode.UnsupportedMediaType,
            _ => HttpStatusCode.BadRequest
        };
        await HttpAssert.ProblemAsync(response, expected);
        Assert.True(response.Headers.CacheControl?.NoStore);
        if (submittedPassword is not null)
            Assert.False((await response.Content.ReadAsStringAsync()).Contains(submittedPassword, StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.Users.AsNoTracking().AnyAsync(x => x.UserName == registration.UserName));
    }

    [Fact]
    public async Task Request_OnApiRootOrLookalikePath_AppliesNoStoreOnlyToApiSegment()
    {
        // Arrange
        using var client = Environment.CreateClient();

        // Act
        using var api = await client.GetAsync("/api");
        using var lookalike = await client.GetAsync("/apiary");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
        Assert.True(api.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.NotFound, lookalike.StatusCode);
        Assert.False(lookalike.Headers.Contains("Cache-Control"));
    }

    private static HttpClient CreateBoundClient(Uri baseAddress)
    {
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (context, ct) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    socket.Bind(new IPEndPoint(IPAddress.Parse("127.0.0.2"), 0));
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
        return new HttpClient(handler) { BaseAddress = baseAddress, Timeout = TimeSpan.FromSeconds(10) };
    }
}

public sealed class SigningSettingsTests : IntegrationTestBase
{
    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("key")]
    public async Task Get_OnRealTokenWithChangedValidationSettings_RejectsWithoutManufacturedCredentials(string setting)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        Environment.Settings["Jwt:" + char.ToUpperInvariant(setting[0]) + setting[1..]] =
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        await Environment.RestartAsync();
        using var client = Environment.CreateBearerClient(auth);

        // Act
        using var response = await client.GetAsync("/api/game-systems");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("empty", false)]
    [InlineData("missing", false)]
    [InlineData("short", false)]
    [InlineData("development-marker", false)]
    [InlineData("minimum", true)]
    [InlineData("multibyte-minimum", true)]
    public async Task Startup_OnSigningKeyGuard_AppliesProductionCharacterBoundaryAndMarkerRule(string category, bool valid)
    {
        // Arrange
        string random = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        Environment.Settings["Jwt:Key"] = category switch
        {
            "empty" => "",
            "missing" => null,
            "short" => random[..31],
            "development-marker" => random + "DeV-kEy",
            "minimum" => random[..32],
            _ => random[..31] + "ж"
        };

        // Act & Assert
        if (!valid)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(Environment.RestartAsync);
            return;
        }
        await Environment.RestartAsync();
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        using var response = await client.GetAsync("/api/game-systems");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
