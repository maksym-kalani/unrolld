using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using NSubstitute;
using Unrolld.Api.Helpers;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Controllers;
using Unrolld.Data.Entities;
using Unrolld.Middleware;

namespace Unrolld.Api.Tests.Helpers;

public class ProblemDetailsHttpTests
{
    [Fact]
    public async Task SendAsync_OnUnmatchedRoute_ReturnsProblemDetails()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/missing/private-canary");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/problems/query?page=private-canary", "page")]
    [InlineData("/problems/identifier/private-canary", "id")]
    public async Task SendAsync_OnBindingFailure_ReturnsSafeFieldProblem(string path, string field)
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync(path);

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty(field).EnumerateArray());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("private-canary")]
    public async Task SendAsync_OnBearerChallenge_ReturnsSafeProblemWithChallenge(string? token)
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();
        if (token is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act
        using var response = await client.GetAsync("/problems/admin");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
        Assert.Equal("Bearer", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
    }

    [Fact]
    public async Task SendAsync_OnInsufficientRole_ReturnsForbiddenProblem()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("User"));

        // Act
        using var response = await client.GetAsync("/problems/admin");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SendAsync_OnUnsupportedMethod_ReturnsMethodProblemWithAllowHeader()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.PostAsync("/problems/query", null);

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.MethodNotAllowed);
        Assert.Contains("GET", response.Content.Headers.Allow);
    }

    [Fact]
    public async Task SendAsync_OnUnsupportedMedia_ReturnsMediaProblem()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.PostAsync("/problems/body", new StringContent("private-canary", Encoding.UTF8, "text/plain"));

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task SendAsync_OnAuthLimitExceeded_ReturnsRateLimitProblem()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();
        for (var request = 0; request < 10; request++)
        {
            using var accepted = await client.GetAsync("/problems/limited");
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        }

        // Act
        using var response = await client.GetAsync("/problems/limited");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task SendAsync_OnPersistenceConcurrencyFailure_ReturnsSafeConflict()
    {
        // Arrange
        await using var app = await CreateAppAsync(new DbUpdateConcurrencyException("private-canary"));
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/problems/exception");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("UserNameIndex", StringConstants.UsernameAlreadyInUse)]
    [InlineData("EmailIndex", StringConstants.EmailAlreadyInUse)]
    public async Task SendAsync_OnKnownUniqueConstraint_ReturnsSafeConflict(string constraint, string title)
    {
        // Arrange
        var provider = new PostgresException("private-canary", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation,
            detail: "private-canary SQL credentials", constraintName: constraint);
        await using var app = await CreateAppAsync(new DbUpdateException("private-canary", provider));
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/problems/exception");

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.Conflict);
        Assert.Equal(title, problem.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData(400)]
    [InlineData(415)]
    public async Task SendAsync_OnPipelineBadRequestException_PreservesSafeClientStatus(int status)
    {
        // Arrange
        await using var app = await CreateAppAsync(new BadHttpRequestException("private-canary framework diagnostics", status));
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/pipeline-exception");

        // Assert
        await AssertProblemAsync(response, (HttpStatusCode)status);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(500)]
    public async Task SendAsync_OnControllerProblem_ReturnsSafeSharedEnvelope(int status)
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync($"/problems/controller-problem/{status}");

        // Assert
        await AssertProblemAsync(response, (HttpStatusCode)status);
    }

    [Fact]
    public async Task SendAsync_OnBufferedPipelineFailure_ClearsPartialResponse()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/pipeline-partial");

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(StringConstants.InternalError, problem.GetProperty("title").GetString());
        Assert.False(response.Headers.Contains("X-Private"));
    }

    [Theory]
    [InlineData("{}", "Password")]
    [InlineData("{\"password\":\"private-canary\"}", "Password")]
    [InlineData("{\"password\":\"private-canary\",", "request")]
    [InlineData("{\"password\":{\"private-canary\":1}}", "request")]
    [InlineData("", "request")]
    public async Task SendAsync_OnInvalidBody_ReturnsSafeFieldErrors(string body, string field)
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Accept.ParseAdd("application/xml");

        // Act
        using var response = await client.PostAsync("/problems/body", new StringContent(body, Encoding.UTF8, "application/json"));

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.NotEmpty(problem.GetProperty("errors").GetProperty(field).EnumerateArray());
    }

    public static TheoryData<Exception, int, string> BusinessFailureCases => new()
    {
        { new PasswordValidationException(["A safe password-policy failure."]), 400, StringConstants.PasswordValidationFailed },
        { new BusinessValidationException("A safe input failure."), 400, "A safe input failure." },
        { new Unrolld.Business.Exceptions.AuthenticationException(StringConstants.InvalidUsernameOrPassword), 401, StringConstants.InvalidUsernameOrPassword },
        { new AuthorizationException(StringConstants.InsufficientPermissions), 403, StringConstants.InsufficientPermissions },
        { new NotFoundException("A safe missing resource."), 404, "A safe missing resource." },
        { new ConflictException("A safe state conflict."), 409, "A safe state conflict." },
        { new InvalidOperationException("private-canary internal diagnostics"), 500, StringConstants.InternalError },
        { new DbUpdateException("private-canary SQL", new InvalidOperationException("private-canary")), 500, StringConstants.InternalError },
        { new DbUpdateException("private-canary", new PostgresException("private-canary", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation, constraintName: "private-canary")), 500, StringConstants.InternalError },
        { new DbUpdateException("private-canary", new PostgresException("private-canary", "ERROR", "ERROR", PostgresErrorCodes.ForeignKeyViolation, constraintName: "UserNameIndex")), 500, StringConstants.InternalError },
        { new NpgsqlException("private-canary connection failure"), 500, StringConstants.InternalError },
    };

    [Theory]
    [MemberData(nameof(BusinessFailureCases))]
    public async Task SendAsync_OnBusinessFailure_PreservesPublicStatusAndMessage(Exception exception, int status, string title)
    {
        // Arrange
        await using var app = await CreateAppAsync(exception);
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/problems/exception");

        // Assert
        var problem = await AssertProblemAsync(response, (HttpStatusCode)status);
        Assert.Equal(title, problem.GetProperty("title").GetString());
        if (exception is PasswordValidationException)
            Assert.Equal("A safe password-policy failure.", problem.GetProperty("errors")[0].GetString());
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(409)]
    [InlineData(415)]
    [InlineData(429)]
    [InlineData(500)]
    public async Task SendAsync_OnBodylessPipelineError_ReturnsSharedProblem(int status)
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync($"/pipeline-status/{status}");

        // Assert
        await AssertProblemAsync(response, (HttpStatusCode)status);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("object")]
    [InlineData("json")]
    [InlineData("content")]
    [InlineData("validation")]
    public async Task SendAsync_OnControllerErrorShape_ReturnsSafeSharedProblem(string shape)
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync($"/problems/controller-error/{shape}");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SendAsync_OnMissingCatalogResource_ReturnsControllerNotFoundProblem()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("User"));

        // Act
        using var response = await client.GetAsync("/api/game-systems/11111111-1111-1111-1111-111111111111");

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SendAsync_OnSuccessfulCatalogOperations_PreservesResultsAndLocation()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken("Admin"));

        // Act
        using var created = await client.PostAsJsonAsync("/api/game-systems", new { name = "Catalog name", description = "Description" });

        // Assert
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("application/json", created.Content.Headers.ContentType?.MediaType);
        Assert.NotNull(created.Headers.Location);
        var resource = await created.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(resource);
        Assert.Equal("Catalog name", resource.Name);
        using var found = await client.GetAsync(created.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        Assert.Equal("application/json", found.Content.Headers.ContentType?.MediaType);
        var fetched = await found.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.Equal(resource.Id, fetched?.Id);
        using var removed = await client.DeleteAsync(created.Headers.Location);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Empty(await removed.Content.ReadAsByteArrayAsync());
        Assert.Null(removed.Content.Headers.ContentType);
    }

    [Fact]
    public async Task SendAsync_OnValidBinding_PreservesInput()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.PostAsJsonAsync("/problems/body", new { password = " aB 9! " });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<ProblemDetailsProbeRequest>();
        Assert.Equal(" aB 9! ", body?.Password);
        using var query = await client.GetAsync("/problems/query?page=7");
        Assert.Equal(HttpStatusCode.OK, query.StatusCode);
        var page = await query.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(7, page.GetProperty("page").GetInt32());
    }

    [Fact]
    public async Task SendAsync_OnRoutingFailure_ReturnsSafeUnexpectedProblem()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/ambiguous/private-canary");

        // Assert
        var problem = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Equal(StringConstants.InternalError, problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task SendAsync_OnUnlistedStatus_UsesGenericProblemType()
    {
        // Arrange
        await using var app = await CreateAppAsync();
        using var client = app.GetTestClient();

        // Act
        using var response = await client.GetAsync("/pipeline-status/418");

        // Assert
        var problem = await AssertProblemAsync(response, (HttpStatusCode)418);
        Assert.Equal("about:blank", problem.GetProperty("type").GetString());
    }

    [Fact]
    public async Task SendAsync_OnEarlyPipelineReadFailure_ReturnsSafeRequestProblem()
    {
        // Arrange
        await using var app = await CreateAppAsync(failLoggingRead: true);
        using var client = app.GetTestClient();

        // Act
        using var response = await client.PostAsync("/problems/body", new StringContent("private-canary"));

        // Assert
        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
    }

    private const string SigningKey = "isolated-http-test-signing-key-not-a-real-credential";

    private static string CreateToken(string role)
        => new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            issuer: "problem-tests", audience: "problem-tests",
            claims: [new Claim("sub", "test-user"), new Claim("stamp", "test-stamp"), new Claim(ClaimTypes.Role, role)],
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                SecurityAlgorithms.HmacSha256)));

    private static async Task<WebApplication> CreateAppAsync(Exception? exception = null, bool failLoggingRead = false)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        if (failLoggingRead)
        {
            var logger = Substitute.For<ILogger<RequestLoggingMiddleware>>();
            logger.IsEnabled(LogLevel.Debug).Returns(true);
            builder.Services.AddSingleton(logger);
        }
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = SigningKey,
            ["Jwt:Issuer"] = "problem-tests",
            ["Jwt:Audience"] = "problem-tests"
        });
        var userManager = Substitute.For<UserManager<AppUser>>(
            Substitute.For<IUserStore<AppUser>>(), null, null, null, null, null, null, null, null);
        userManager.FindByIdAsync("test-user").Returns(new AppUser { Id = "test-user", SecurityStamp = "test-stamp" });
        builder.Services.AddSingleton<Exception>(exception ?? new InvalidOperationException("private-canary"));
        builder.Services.AddSingleton(userManager);
        var catalog = Substitute.For<IGameSystemService>();
        var catalogItem = new GameSystemResponse { Id = Guid.Parse("22222222-2222-2222-2222-222222222222"), Name = "Catalog name" };
        catalog.CreateAsync(Arg.Any<CreateGameSystemRequest>(), Arg.Any<CancellationToken>()).Returns(catalogItem);
        catalog.GetByIdAsync(catalogItem.Id, Arg.Any<CancellationToken>()).Returns(catalogItem);
        catalog.DeleteAsync(catalogItem.Id, Arg.Any<CancellationToken>()).Returns(true);
        builder.Services.AddSingleton(catalog);
        builder.Services.AddJwtAuthentication(builder.Configuration, builder.Environment);
        builder.Services.AddAuthorizationPolicies();
        builder.Services.AddAuthRateLimiting();
        builder.Services.AddApiControllers()
            .AddApplicationPart(typeof(ProblemDetailsProbeController).Assembly)
            .AddApplicationPart(typeof(GameSystemsController).Assembly);
        var app = builder.Build();
        if (failLoggingRead)
        {
            app.Use(async (context, next) =>
            {
                var body = Substitute.For<Stream>();
                body.CanSeek.Returns(true);
                body.CanRead.Returns(true);
                body.When(stream =>
                {
                    _ = stream.ReadAsync(Arg.Any<Memory<byte>>(), Arg.Any<CancellationToken>()).AsTask();
                }).Do(_ => throw new BadHttpRequestException("private-canary", 400));
                context.Request.Body = body;
                context.Request.ContentLength = 1;
                await next(context);
            });
        }

        app.UseAppMiddleware();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/pipeline-partial", async (HttpContext context) =>
        {
            context.Response.ContentType = "text/plain";
            context.Response.ContentLength = 14;
            context.Response.Headers["X-Private"] = "private-canary";
            await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes("private-canary"));
            throw context.RequestServices.GetRequiredService<Exception>();
        });
        app.MapGet("/pipeline-exception", (HttpContext context) => Task.FromException(context.RequestServices.GetRequiredService<Exception>()));
        app.MapGet("/pipeline-status/{status:int}", (HttpContext context, int status) =>
        {
            context.Response.StatusCode = status;
            return Task.CompletedTask;
        });
        foreach (var result in new[] { "one", "two" })
        {
            app.MapGet("/ambiguous/{value}", () => result);
        }
        app.MapControllers();
        await app.StartAsync();
        return app;
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("private-canary", body);
        var problem = JsonDocument.Parse(body).RootElement.Clone();
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("traceId").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.True(Uri.IsWellFormedUriString(problem.GetProperty("type").GetString(), UriKind.Absolute));
        var expectedType = status switch
        {
            HttpStatusCode.MethodNotAllowed => "https://tools.ietf.org/html/rfc9110#section-15.5.6",
            HttpStatusCode.UnsupportedMediaType => "https://tools.ietf.org/html/rfc9110#section-15.5.16",
            HttpStatusCode.TooManyRequests => "https://tools.ietf.org/html/rfc6585#section-4",
            _ => null
        };
        if (expectedType is not null)
            Assert.Equal(expectedType, problem.GetProperty("type").GetString());
        Assert.False(problem.TryGetProperty("exception", out _));
        Assert.False(problem.TryGetProperty("stackTrace", out _));
        return problem;
    }
}
