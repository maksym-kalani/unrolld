using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class UserProfilesTests : IntegrationTestBase
{
    [Fact]
    public async Task GetProfile_OnVisibleAccount_ReturnsProfileAndOrderedLinksWithoutLinkIds()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        await using (var db = Environment.CreateDbContext())
        {
            db.UserProfileLinks.AddRange(
                new UserProfileLink { Id = Guid.NewGuid(), UserId = target.Id, Label = "Second", Url = "https://example.test/second", Position = 1 },
                new UserProfileLink { Id = Guid.NewGuid(), UserId = target.Id, Label = "First", Url = "https://example.test/first", Position = 0 });
            await db.SaveChangesAsync();
        }

        // Act
        using var response = await client.GetAsync($"/api/users/{target.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var profile = json.RootElement;
        Assert.Equal(target.Id, profile.GetProperty("id").GetString());
        Assert.Equal(target.UserName, profile.GetProperty("userName").GetString());
        Assert.Equal(["User"], profile.GetProperty("roles").EnumerateArray().Select(role => role.GetString()));
        Assert.True(profile.GetProperty("createdAt").TryGetDateTime(out _));
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("profilePictureId").ValueKind);
        var links = profile.GetProperty("links").EnumerateArray().ToArray();
        Assert.Equal(["First", "Second"], links.Select(link => link.GetProperty("label").GetString()));
        Assert.All(links, link => Assert.Equal(["label", "url"], link.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task ReplaceProfileLinks_OnOwnerReplacementAndClear_PersistsSubmittedOrder()
    {
        // Arrange
        var owner = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        await using (var db = Environment.CreateDbContext())
        {
            db.UserProfileLinks.Add(new UserProfileLink
            {
                Id = Guid.NewGuid(),
                UserId = owner.Id,
                Label = "Old link",
                Url = "https://example.test/old",
                Position = 0
            });
            await db.SaveChangesAsync();
        }

        var request = new ReplaceUserProfileLinksRequest
        {
            Links =
            [
                new() { Label = "Second", Url = "https://example.test/second" },
                new() { Label = "First", Url = "https://example.test/first" }
            ]
        };

        // Act
        using var response = await client.PutAsJsonAsync($"/api/users/{owner.Id}/links", request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var links = json.RootElement.EnumerateArray().ToArray();
        Assert.Equal(["Second", "First"], links.Select(link => link.GetProperty("label").GetString()));
        Assert.All(links, link => Assert.Equal(["label", "url"], link.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)));
        await using (var db = Environment.CreateDbContext())
        {
            Assert.Equal(["Second", "First"], await db.UserProfileLinks.AsNoTracking().Where(link => link.UserId == owner.Id)
                .OrderBy(link => link.Position).Select(link => link.Label).ToListAsync());
        }

        using var clear = await client.PutAsJsonAsync($"/api/users/{owner.Id}/links", new ReplaceUserProfileLinksRequest());
        Assert.Equal(HttpStatusCode.OK, clear.StatusCode);
        Assert.True(clear.Headers.CacheControl?.NoStore);
        await using var verify = Environment.CreateDbContext();
        Assert.Empty(await verify.UserProfileLinks.AsNoTracking().Where(link => link.UserId == owner.Id).ToListAsync());
    }

    [Theory]
    [InlineData("User", HttpStatusCode.Forbidden)]
    [InlineData("Moderator", HttpStatusCode.Forbidden)]
    public async Task ReplaceProfileLinks_OnOtherAccountDeniedBeforeTargetLookup(string role, HttpStatusCode expected)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync(role);
        var missingId = Guid.NewGuid().ToString();
        var request = new ReplaceUserProfileLinksRequest
        {
            Links = [new() { Label = "Profile", Url = "https://example.test" }]
        };

        // Act
        using var response = await client.PutAsJsonAsync($"/api/users/{missingId}/links", request);

        // Assert
        await HttpAssert.ProblemAsync(response, expected);
    }

    [Fact]
    public async Task ReplaceProfileLinks_OnBannedTargetAsAdmin_UpdatesStaffLinksButProfileIsHidden()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var now = DateTime.UtcNow;
        await using (var db = Environment.CreateDbContext())
        {
            db.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = target.Id,
                BannedAt = now,
                BannedUntil = now.AddDays(1),
                Reason = "test"
            });
            await db.SaveChangesAsync();
        }
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var request = new ReplaceUserProfileLinksRequest
        {
            Links = [new() { Label = "During ban", Url = "https://example.test/banned" }]
        };

        // Act
        using var write = await admin.PutAsJsonAsync($"/api/users/{target.Id}/links", request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, write.StatusCode);
        using var hidden = await admin.GetAsync($"/api/users/{target.Id}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var staff = await admin.GetAsync($"/api/users/staff?id={target.Id}");
        Assert.Equal(HttpStatusCode.OK, staff.StatusCode);
        using var staffJson = JsonDocument.Parse(await staff.Content.ReadAsStringAsync());
        var staffLinks = staffJson.RootElement.GetProperty("items")[0].GetProperty("links").EnumerateArray().ToArray();
        Assert.Equal("During ban", Assert.Single(staffLinks).GetProperty("label").GetString());
        Assert.Equal(JsonValueKind.True, staffJson.RootElement.GetProperty("items")[0].GetProperty("isBanned").ValueKind);
        Assert.DoesNotContain("id", staffLinks[0].EnumerateObject().Select(item => item.Name));
    }
}
