using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class DeletedDirectoryTests : IntegrationTestBase
{
    [Theory]
    [InlineData("original-name", 0)]
    [InlineData("original-email", 0)]
    [InlineData("replacement-name", 0)]
    [InlineData("replacement-email", 0)]
    [InlineData("role", 0)]
    [InlineData("label", 1)]
    public async Task QueryStaff_OnDeletedFilters_UsesOnlyAnonymousValues(string category, int expected)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("Moderator");
        string userName = category.StartsWith("replacement", StringComparison.Ordinal)
            ? "deleted-user-" + target.Id : target.UserName;
        string email = category.StartsWith("replacement", StringComparison.Ordinal)
            ? "deleted-" + target.Id + "@deleted.invalid" : target.Email;
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.UserName = userName;
            user.Email = email;
            user.DeletedAt = DateTime.UtcNow;
            await arrange.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("Admin");
        string query = category switch
        {
            "role" => "Role=Moderator",
            "label" => "Search=DELETED%20USER",
            _ => "Search=" + Uri.EscapeDataString(category.EndsWith("email", StringComparison.Ordinal) ? email : userName),
        };

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>(
            "/api/users/staff?IsDeleted=true&" + query);

        // Assert
        Assert.NotNull(page);
        Assert.Equal(expected, page.TotalCount);
        Assert.Equal(expected, page.Items.Count);
        Assert.All(page.Items, item => Assert.Equal("deleted user", item.UserName));
        await using var db = Environment.CreateDbContext();
        var stored = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal(userName, stored.UserName);
        Assert.Equal(email, stored.Email);
        Assert.NotEmpty(await db.UserRoles.AsNoTracking().Where(x => x.UserId == target.Id).ToListAsync());
    }

    [Theory]
    [InlineData("UserName", "Asc")]
    [InlineData("UserName", "Desc")]
    [InlineData("Email", "Asc")]
    [InlineData("Email", "Desc")]
    [InlineData("", "Desc")]
    public async Task QueryStaff_OnDeletedIdentitySorts_OrdersBySafeValuesAndInternalTie(string sort, string direction)
    {
        // Arrange
        var first = await Environment.CreateActorAsync("User");
        var second = await Environment.CreateActorAsync("Moderator");
        var actors = new[] { first, second }.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        DateTime epoch = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await using (var arrange = Environment.CreateDbContext())
        {
            for (int i = 0; i < actors.Length; i++)
            {
                var user = await arrange.Users.SingleAsync(x => x.Id == actors[i].Id);
                user.UserName = i == 0 ? "z-former" : "a-former";
                user.Email = i == 0 ? "z@example.test" : "a@example.test";
                user.CreatedAt = epoch.AddDays(i);
                user.DeletedAt = DateTime.UtcNow;
            }
            await arrange.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>(
            $"/api/users/staff?IsDeleted=true&SortBy={sort}&SortDirection={direction}");

        // Assert
        Assert.NotNull(page);
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(new[] { epoch, epoch.AddDays(1) }, page.Items.Select(x => x.CreatedAt));
        Assert.All(page.Items, item =>
        {
            Assert.Equal("deleted user", item.UserName);
            Assert.Null(item.Id);
            Assert.Null(item.Email);
            Assert.Null(item.Roles);
        });
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    public async Task QueryStaff_OnDeletedBanFilter_PreservesOperationalStatus(bool? banned, int expected)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        await using (var arrange = Environment.CreateDbContext())
        {
            var rows = await arrange.Users.Where(x => x.Id == target.Id || x.Id == other.Id).ToListAsync();
            foreach (var row in rows)
                row.DeletedAt = DateTime.UtcNow;
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = target.Id,
                BannedAt = DateTime.UtcNow.AddDays(-1),
                Reason = "retained",
            });
            await arrange.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>(
            "/api/users/staff?IsDeleted=true" + (banned.HasValue ? "&IsBanned=" + banned : ""));

        // Assert
        Assert.NotNull(page);
        Assert.Equal(expected, page.TotalCount);
        Assert.Equal(expected, page.Items.Count);
        Assert.All(page.Items, item =>
        {
            Assert.Null(item.Id);
            Assert.Null(item.Email);
            Assert.Null(item.Roles);
            Assert.True(item.IsDeleted);
            Assert.Equal("deleted user", item.UserName);
            if (banned.HasValue)
                Assert.Equal(banned.Value, item.IsBanned);
        });
        if (!banned.HasValue)
            Assert.Single(page.Items, x => x.IsBanned);
    }

    [Fact]
    public async Task QueryStaff_OnAdministrativeDeletion_ProjectsAnonymousEntryWithoutStorageCleanup()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var deletion = await client.DeleteAsync("/api/users/" + target.Id);
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>("/api/users/staff?IsDeleted=true");

        // Assert
        Assert.NotNull(page);
        var item = Assert.Single(page.Items);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("deleted user", item.UserName);
        Assert.Null(item.Id);
        Assert.Null(item.Email);
        Assert.Null(item.Roles);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Users.AsNoTracking().SingleAsync(x => x.Id == target.Id);
        Assert.Equal("deleted-user-" + target.Id, stored.UserName);
        Assert.Equal("deleted-" + target.Id + "@deleted.invalid", stored.Email);
        Assert.NotNull(stored.DeletedAt);
    }

    [Fact]
    public async Task QueryStaff_OnLegacyDeletedAccount_HidesFormerIdentity()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User", "Moderator");
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.DeletedAt = DateTime.UtcNow;
            await arrange.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("Admin");

        // Act
        using var response = await client.GetAsync("/api/users/staff?IsDeleted=true");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, json.RootElement.GetProperty("totalCount").GetInt32());
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("deleted user", item.GetProperty("userName").GetString());
        foreach (string field in new[] { "id", "email", "roles" })
            Assert.True(!item.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null);
        Assert.True(item.GetProperty("isDeleted").GetBoolean());
        string body = json.RootElement.GetRawText();
        Assert.DoesNotContain(target.Id, body, StringComparison.Ordinal);
        Assert.DoesNotContain(target.UserName, body, StringComparison.Ordinal);
        Assert.DoesNotContain(target.Email, body, StringComparison.Ordinal);
    }
}
