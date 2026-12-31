using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Unrolld.Api.Extensions;
using Xunit;

namespace Unrolld.IntegrationTests;

public sealed class FrontendHostingTests
{
    [Fact]
    public async Task FrontendFallback_PreservesApiMethodAndMissingAssetResponses()
    {
        var webRoot = Directory.CreateTempSubdirectory();
        try
        {
            const string html = "<div id=\"app\"></div>";
            await File.WriteAllTextAsync(Path.Combine(webRoot.FullName, "index.html"), html);
            await File.WriteAllTextAsync(Path.Combine(webRoot.FullName, "manifest.webmanifest"), "{}");
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = webRoot.FullName });
            builder.WebHost.UseTestServer();
            await using var app = builder.Build();
            app.UseFrontendAssets();
            app.UseRouting();
            app.UseFrontendFallback();
            app.MapPost("/api/auth/login", () => Results.NoContent());
            await app.StartAsync();
            using var client = app.GetTestClient();

            foreach (var path in new[] { "/", "/login", "/campaigns/123/sessions" })
            {
                using var page = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.OK, page.StatusCode);
                Assert.Equal(html, await page.Content.ReadAsStringAsync());
                Assert.True(page.Headers.CacheControl?.NoCache);
            }

            using var wrongMethod = await client.GetAsync("/api/auth/login");
            Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
            using var apiAction = await client.PostAsync("/api/auth/login", content: null);
            Assert.Equal(HttpStatusCode.NoContent, apiAction.StatusCode);
            foreach (var path in new[] { "/api", "/api/missing", "/assets/missing", "/assets/missing.js", "/fonts/missing", "/reference-art/missing", "/swagger/missing" })
            {
                using var missing = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
                Assert.NotEqual(html, await missing.Content.ReadAsStringAsync());
            }

            using var manifest = await client.GetAsync("/manifest.webmanifest");
            Assert.Equal(HttpStatusCode.OK, manifest.StatusCode);
            Assert.Equal("application/manifest+json", manifest.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            webRoot.Delete(recursive: true);
        }
    }
}
