using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Api.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Controllers;

namespace Unrolld.Api.Tests.Controllers;

public class InputValidationHttpTests(InputValidationHttpTests.HttpFixture fixture)
    : IClassFixture<InputValidationHttpTests.HttpFixture>
{
    [Theory]
    [InlineData("SortDirection=sideways")]
    [InlineData("SortDirection=999")]
    [InlineData("SortDirection=-1")]
    [InlineData("SortDirection=1.5")]
    [InlineData("SortDirection=AscDesc")]
    [InlineData("SortDirection=999&SortBy=")]
    [InlineData("SortBy=Name%00")]
    [InlineData("Name=canary%00")]
    [InlineData("Page=0")]
    [InlineData("PageSize=101")]
    public async Task GetAll_OnInvalidBoundInput_Returns400WithoutCallingService(string query)
    {
        using var response = await fixture.Client.GetAsync("/api/game-systems?" + query);
        await AssertSafeValidationAsync(response);
        Assert.Empty(fixture.Catalog.ReceivedCalls());
    }

    public static IEnumerable<object[]> InvalidBodies()
    {
        yield return ["/api/game-systems", new { Name = "canary\0" }];
        yield return ["/api/game-systems", new { Name = new string('x', 201) }];
        yield return ["/api/game-systems", new { Name = " " }];
        yield return ["/api/game-systems", new { Name = "Valid", Description = "canary\0" }];
        yield return ["/api/game-systems", new { Name = "Valid", CoverImageUrl = "canary\0" }];
        yield return ["/api/auth/register", new { UserName = "valid", Email = new string('e', 251) + "@e.com", Password = "Valid123!" }];
        yield return ["/api/auth/register", new { UserName = "valid", Email = "valid@example.com", Password = "Aa1!" + new string('x', 125) }];
        yield return ["/api/auth/login", new { UserName = "valid", Password = "canary\0password" }];
        yield return ["/api/auth/login", new { UserName = "valid", Password = "Aa1!xxx" }];
        yield return ["/api/auth/change-password", new { CurrentPassword = "Current1!", NewPassword = "canary\0password" }];
        yield return ["/api/auth/reset-password", new { Email = "valid@example.com", Token = "canary\0", NewPassword = "Valid123!" }];
    }

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Post_OnInvalidBoundInput_Returns400WithoutCallingService(string path, object body)
    {
        using var response = await fixture.Client.PostAsJsonAsync(path, body);
        await AssertSafeValidationAsync(response);
        Assert.Empty(fixture.Catalog.ReceivedCalls());
        Assert.Empty(fixture.Auth.ReceivedCalls());
    }

    private static async Task AssertSafeValidationAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("canary", body);
        Assert.DoesNotContain("Exception", body);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(400, json.RootElement.GetProperty("status").GetInt32());
        Assert.True(json.RootElement.TryGetProperty("errors", out _));
    }

    public sealed class HttpFixture : IAsyncLifetime
    {
        private WebApplication _app = null!;
        public HttpClient Client { get; private set; } = null!;
        public IGameSystemService Catalog { get; } = Substitute.For<IGameSystemService>();
        public IAuthService Auth { get; } = Substitute.For<IAuthService>();

        public async Task InitializeAsync()
        {
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(GameSystemsController).Assembly.FullName,
                EnvironmentName = "Production"
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddControllers().AddApplicationPart(typeof(GameSystemsController).Assembly);
            builder.Services.AddAuthorizationPolicies();
            builder.Services.AddSingleton(Catalog);
            builder.Services.AddSingleton(Auth);
            _app = builder.Build();
            _app.UseAuthorization();
            _app.MapControllers().AllowAnonymous();
            await _app.StartAsync();
            var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            Client = new HttpClient { BaseAddress = new Uri(address) };
        }

        public async Task DisposeAsync()
        {
            Client.Dispose();
            await _app.DisposeAsync();
        }
    }
}
