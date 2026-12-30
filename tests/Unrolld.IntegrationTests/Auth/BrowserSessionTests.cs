using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Net.Http.Headers;
using Unrolld.Business.Models.Auth;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class BrowserSessionTests : IntegrationTestBase
{
    private const string SessionRoute = "/api/auth/session";
    private static readonly string CookieName = ".AspNetCore." + IdentityConstants.ApplicationScheme;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restore_OnBrowserLoginOrRegistration_IssuesIndependentTokensUntilLogout(bool register)
    {
        // Arrange
        using var browser = Environment.CreateClient();
        browser.DefaultRequestHeaders.Add("X-Unrolld-Web", "1");
        browser.DefaultRequestHeaders.Add("Origin", browser.BaseAddress!.GetLeftPart(UriPartial.Authority));
        using var entry = register
            ? await browser.PostAsJsonAsync("/api/auth/register", new RegisterRequest
            {
                UserName = "browser-user",
                Email = "browser@example.test",
                Password = "Browser!Pass1"
            })
            : await LoginAsync(browser);
        Assert.Equal(register ? HttpStatusCode.Created : HttpStatusCode.OK, entry.StatusCode);
        var cookie = Assert.Single(entry.Headers.GetValues("Set-Cookie").Select(value => SetCookieHeaderValue.Parse(value)),
            item => item.Name == CookieName);
        browser.DefaultRequestHeaders.Add("Cookie", $"{cookie.Name}={cookie.Value}");

        // Act
        using var foreignRequest = new HttpRequestMessage(HttpMethod.Post, SessionRoute);
        foreignRequest.Headers.Add("Origin", "https://another.example.test");
        using var foreign = await browser.SendAsync(foreignRequest);
        using var cookieOnly = await browser.GetAsync("/api/notifications/unseen-count");
        using var first = await browser.PostAsync(SessionRoute, null);
        using var second = await browser.PostAsync(SessionRoute, null);
        first.EnsureSuccessStatusCode();
        second.EnsureSuccessStatusCode();
        var firstAuth = await first.Content.ReadFromJsonAsync<AuthResponse>() ?? throw new InvalidOperationException();
        var secondAuth = await second.Content.ReadFromJsonAsync<AuthResponse>() ?? throw new InvalidOperationException();
        using var bearer = Environment.CreateBearerClient(firstAuth);
        using var count = await bearer.GetAsync("/api/notifications/unseen-count");
        using var revoke = new HttpRequestMessage(HttpMethod.Post, "/api/auth/revoke");
        revoke.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secondAuth.AccessToken);
        using var signedOut = await browser.SendAsync(revoke);
        using var stale = await browser.PostAsync(SessionRoute, null);

        // Assert
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(SameSiteMode.Lax, cookie.SameSite);
        Assert.Null(cookie.Expires);
        Assert.Null(cookie.MaxAge);
        Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, cookieOnly.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        Assert.False(first.Headers.Contains("Set-Cookie"));
        Assert.NotEqual(firstAuth.RefreshToken, secondAuth.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, count.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        Assert.Contains(signedOut.Headers.GetValues("Set-Cookie"), item =>
            item.StartsWith(CookieName + "=;", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
    }

    private async Task<HttpResponseMessage> LoginAsync(HttpClient client)
    {
        var actor = await Environment.CreateActorAsync("User");
        return await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            UserName = actor.UserName,
            Password = actor.Password
        });
    }
}
