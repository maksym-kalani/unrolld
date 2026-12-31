using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class DirectoryTests : IntegrationTestBase
{
    private readonly QueryProbe _query = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_query);

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("invalid", HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    [InlineData("User", HttpStatusCode.OK)]
    [InlineData("Moderator", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    public async Task Query_OnCaller_EnforcesAuthenticationAndReturnsOrdinaryContract(string? role, HttpStatusCode expected)
    {
        // Arrange
        string? actorRole = role == "invalid" ? null : role;
        using var client = await Environment.CreateRoleClientAsync(actorRole);
        if (role == "invalid")
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");

        // Act
        using var response = await client.GetAsync("/api/users");

        // Assert
        if (expected != HttpStatusCode.OK)
        {
            await HttpAssert.ProblemAsync(response, expected);
            return;
        }
        Assert.Equal(expected, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var first = json.RootElement.GetProperty("items")[0];
        string[] keys = ["id", "profilePictureId", "userName"];
        Assert.Equal(keys, first.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal(JsonValueKind.Number, first.GetProperty("id").ValueKind);
        Assert.Equal(JsonValueKind.Null, first.GetProperty("profilePictureId").ValueKind);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(JsonValueKind.String, first.GetProperty("userName").ValueKind);
        Assert.Equal(1, json.RootElement.GetProperty("page").GetInt32());
        Assert.Equal(20, json.RootElement.GetProperty("pageSize").GetInt32());
    }

    [Theory]
    [InlineData("User", HttpStatusCode.Forbidden)]
    [InlineData("Moderator", HttpStatusCode.OK)]
    [InlineData("Admin", HttpStatusCode.OK)]
    public async Task QueryStaff_OnCaller_EnforcesStaffAuthorization(string role, HttpStatusCode expected)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync(role);

        // Act
        using var response = await client.GetAsync("/api/users/staff");

        // Assert
        if (expected == HttpStatusCode.Forbidden)
            await HttpAssert.ProblemAsync(response, expected);
        else
        {
            Assert.Equal(expected, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
        }
    }

    [Theory]
    [InlineData("Email=")]
    [InlineData("Roles=")]
    [InlineData("SortBy=Roles")]
    [InlineData("Role=false")]
    [InlineData("Role=&id=")]
    [InlineData("IsBanned=garbage")]
    [InlineData("IsDeleted=false")]
    [InlineData("eMaIl[0]=x")]
    [InlineData("filter.Email=x")]
    [InlineData("SortBy=UserName&SortBy=Email")]
    [InlineData("SortBy=Email&Page=garbage")]
    public async Task Query_OnProtectedRawInput_ReturnsForbiddenWithoutReadingDirectory(string query)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        var directoryReads = TrackDirectoryReads();

        // Act
        using var response = await client.GetAsync("/api/users?" + query);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal(0, directoryReads());
    }

    [Fact]
    public async Task Query_OnExactId_ReturnsMatchingAccountWithNormalPaging()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        string url = $"/api/users?id={actor.Id}";

        // Act
        var first = await client.GetFromJsonAsync<PagedResponse<UserResponse>>(url);
        var next = await client.GetFromJsonAsync<PagedResponse<UserResponse>>(url + "&Page=2");

        // Assert
        Assert.NotNull(first);
        Assert.NotNull(next);
        Assert.Equal(actor.Id, Assert.Single(first.Items).Id);
        Assert.Equal(1, first.TotalCount);
        Assert.Equal(1, next.TotalCount);
        Assert.Empty(next.Items);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("different-number")]
    [InlineData("maximum")]
    [InlineData("conflicting-search")]
    public async Task Query_OnNoExactIdMatchAcrossFilters_ReturnsEmptyPage(string condition)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        string query = condition switch
        {
            "unknown" => $"id={266L}",
            "different-number" => $"id={actor.Id * 10}",
            "maximum" => $"id={long.MaxValue}",
            _ => $"id={actor.Id}&Search=no-match-{Guid.NewGuid():N}"
        };

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<UserResponse>>("/api/users?" + query);

        // Assert
        Assert.NotNull(page);
        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("", "%20%09")]
    [InlineData("", "0")]
    [InlineData("", "-1")]
    [InlineData("", "%00")]
    [InlineData("", "not-a-number")]
    [InlineData("", "9223372036854775808")]
    [InlineData("/staff", "")]
    [InlineData("/staff", "%20%09")]
    public async Task Query_OnInvalidId_ReturnsBadRequestWithoutReadingDirectory(string path, string encodedId)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var directoryReads = TrackDirectoryReads();

        // Act
        using var response = await client.GetAsync($"/api/users{path}?id={encodedId}");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(0, directoryReads());
    }

    private Func<int> TrackDirectoryReads()
    {
        int reads = 0;
        _query.BeforeRead = sql =>
        {
            if (sql.Contains("\"AspNetUsers\"", StringComparison.Ordinal)
                && (sql.Contains("count(*)", StringComparison.Ordinal) || sql.Contains("ORDER BY", StringComparison.Ordinal)))
                Interlocked.Increment(ref reads);
            return Task.CompletedTask;
        };
        return () => Volatile.Read(ref reads);
    }

    [Theory]
    [InlineData("username", 1)]
    [InlineData("email", 1)]
    [InlineData("spaces", 0)]
    [InlineData("blank", 1)]
    [InlineData("role", 1)]
    [InlineData("role-case", 0)]
    [InlineData("role-spaces", 0)]
    [InlineData("role-unknown", 0)]
    [InlineData("role-blank", 1)]
    [InlineData("combined", 1)]
    [InlineData("combined-miss", 0)]
    [InlineData("unicode", 1)]
    [InlineData("percent", 1)]
    public async Task Query_OnStaffFilters_PreservesLiteralMatchingAndExactRoleAndTotals(string category, int expected)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User", "Moderator");
        string marker = Guid.NewGuid().ToString("N");
        await Environment.WithIdentityAsync(async manager =>
        {
            var user = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
            Assert.NotNull(user);
            Assert.True((await manager.SetUserNameAsync(user, "directory_" + marker)).Succeeded);
            Assert.True((await manager.SetEmailAsync(user, "ж%_" + marker + "@example.test")).Succeeded);
        });
        using var client = await Environment.CreateAuthenticatedClientAsync("Admin");
        string search = category switch
        {
            "username" => "DIRECTORY_" + marker.ToUpperInvariant(),
            "email" => "@EXAMPLE.TEST",
            "spaces" => " directory_" + marker + " ",
            "blank" => "  ",
            "unicode" => "ж%_" + marker,
            "percent" => "%_" + marker,
            _ => marker
        };
        string role = category switch
        {
            "role-case" => "moderator",
            "role-spaces" => " Moderator ",
            "role-unknown" => "absent",
            "combined-miss" => "Admin",
            "role-blank" => "  ",
            _ => "Moderator"
        };
        string query = $"Search={Uri.EscapeDataString(search)}&Role={Uri.EscapeDataString(role)}";

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>("/api/users/staff?" + query);

        // Assert
        Assert.NotNull(page);
        Assert.Equal(expected, page.TotalCount);
        Assert.Equal(expected, page.Items.Count);
        if (expected == 1)
        {
            var item = Assert.Single(page.Items);
            Assert.Equal(actor.Id, item.Id);
            Assert.Contains("Moderator", item.Roles!);
            Assert.Contains("User", item.Roles!);
        }
    }

    [Fact]
    public async Task Query_OnCurrentlyBannedAccount_HidesItFromOrdinaryButKeepsItForStaff()
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.UserBans.Add(new UserBan
            {
                UserId = target.Id,
                Reason = "directory visibility",
                BannedAt = DateTime.UtcNow
            });
            await arrange.SaveChangesAsync();
        }
        using var user = await Environment.CreateAuthenticatedClientAsync("User");
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");

        // Act
        var ordinary = await user.GetFromJsonAsync<PagedResponse<UserResponse>>($"/api/users?id={target.Id}");
        var staffPage = await staff.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?id={target.Id}");

        // Assert
        Assert.NotNull(ordinary);
        Assert.NotNull(staffPage);
        Assert.Empty(ordinary.Items);
        Assert.Equal(0, ordinary.TotalCount);
        Assert.True(Assert.Single(staffPage.Items).IsBanned);
    }

    [Theory]
    [InlineData("permanent", true)]
    [InlineData("future", true)]
    [InlineData("past", false)]
    [InlineData("lifted", false)]
    [InlineData("failed-lockout", false)]
    public async Task Query_OnBanState_UsesActiveModerationInsteadOfIdentityLockout(string state, bool active)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        await using (var arrange = Environment.CreateDbContext())
        {
            if (state == "failed-lockout")
            {
                var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
                user.LockoutEnd = DateTimeOffset.UtcNow.AddDays(1);
            }
            else
            {
                arrange.UserBans.Add(new UserBan
                {
                    UserId = actor.Id,
                    Reason = "state",
                    BannedAt = DateTime.UtcNow.AddDays(-2),
                    BannedUntil = state switch { "permanent" => null, "past" => DateTime.UtcNow.AddDays(-1), _ => DateTime.UtcNow.AddDays(1) },
                    UnbannedAt = state == "lifted" ? DateTime.UtcNow.AddDays(-1) : null
                });
            }
            await arrange.SaveChangesAsync();
        }

        // Act
        var filtered = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?Search={actor.UserName}&IsBanned={active}");
        var opposite = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?Search={actor.UserName}&IsBanned={!active}");
        var unfiltered = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?Search={actor.UserName}");

        // Assert
        Assert.NotNull(filtered);
        Assert.NotNull(opposite);
        Assert.NotNull(unfiltered);
        Assert.Equal(active, Assert.Single(filtered.Items).IsBanned);
        Assert.Equal(active, Assert.Single(unfiltered.Items).IsBanned);
        Assert.Empty(opposite.Items);
        Assert.Equal(0, opposite.TotalCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Query_OnBanExpiryBetweenReads_UsesCapturedEvaluationForFilterAndDisplay(bool filtered)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        long banId;
        var bannedAt = DateTime.UtcNow.AddDays(-1);
        await using (var arrange = Environment.CreateDbContext())
        {
            var ban = new UserBan { UserId = target.Id, Reason = "expires", BannedAt = bannedAt };
            arrange.UserBans.Add(ban);
            await arrange.SaveChangesAsync();
            banId = ban.Id;
        }
        DateTime end = default;
        bool enrichmentRead = false;
        int armed = 1;
        _query.BeforeRead = async sql =>
        {
            if (sql.Contains("SELECT DISTINCT", StringComparison.Ordinal) && sql.Contains("\"UserBans\"", StringComparison.Ordinal))
                enrichmentRead = true;
            if (!sql.Contains("count(*)", StringComparison.Ordinal) || !sql.Contains("\"AspNetUsers\"", StringComparison.Ordinal)
                || Interlocked.Exchange(ref armed, 0) != 1)
                return;
            await using var arrange = Environment.CreateDbContext();
            var row = await arrange.UserBans.SingleAsync(x => x.Id == banId);
            end = DateTime.UtcNow.AddSeconds(1);
            row.BannedUntil = end;
            await arrange.SaveChangesAsync();
            var remaining = end - DateTime.UtcNow + TimeSpan.FromMilliseconds(100);
            if (remaining > TimeSpan.Zero)
                await Task.Delay(remaining);
        };

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>(
            $"/api/users/staff?Search={target.UserName}" + (filtered ? "&IsBanned=true" : ""));
        _query.BeforeRead = null;

        // Assert
        Assert.NotNull(page);
        var item = Assert.Single(page.Items);
        Assert.Equal(target.Id, item.Id);
        Assert.True(item.IsBanned);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal(!filtered, enrichmentRead);
        Assert.True(end < DateTime.UtcNow);
        await using var db = Environment.CreateDbContext();
        var stored = await db.UserBans.AsNoTracking().SingleAsync(x => x.Id == banId);
        Assert.Equal(target.Id, stored.UserId);
        Assert.Equal(bannedAt, stored.BannedAt, TimeSpan.FromMilliseconds(1));
        Assert.Equal(end, stored.BannedUntil!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Equal("expires", stored.Reason);
        Assert.Null(stored.UnbannedAt);
        Assert.Null(stored.UnbannedByUserId);
        Assert.Null(stored.UnbanReason);
        var later = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?Search={target.UserName}&IsBanned=true");
        Assert.NotNull(later);
        Assert.Empty(later.Items);
        var laterUnfiltered = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?Search={target.UserName}");
        Assert.NotNull(laterUnfiltered);
        Assert.False(Assert.Single(laterUnfiltered.Items).IsBanned);
    }

    [Theory]
    [InlineData("UserName", "Asc")]
    [InlineData("username", "Desc")]
    [InlineData("Email", "Asc")]
    [InlineData("email", "Desc")]
    [InlineData("CreatedAt", "Asc")]
    [InlineData("createdat", "Desc")]
    [InlineData("", "Desc")]
    public async Task Query_OnStaffSorts_ReturnsStablePagesAndDefaultDirection(string field, string direction)
    {
        // Arrange
        string marker = Guid.NewGuid().ToString("N");
        var rows = new List<User>();
        foreach (string suffix in new[] { "a", "b", "c" })
        {
            var actor = await Environment.CreateActorAsync("User");
            await Environment.WithIdentityAsync(async manager =>
            {
                var user = await manager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture));
                Assert.NotNull(user);
                Assert.True((await manager.SetUserNameAsync(user, marker + suffix)).Succeeded);
                Assert.True((await manager.SetEmailAsync(user, suffix + marker + "@example.test")).Succeeded);
            });
            await using var arrange = Environment.CreateDbContext();
            var stored = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            stored.CreatedAt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            await arrange.SaveChangesAsync();
            rows.Add(await arrange.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id));
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("Admin");
        Func<User, object> key = field.ToLowerInvariant() switch { "email" => x => x.Email!, "createdat" => x => x.CreatedAt, _ => x => x.UserName! };
        bool desc = field.Length > 0 && direction == "Desc";
        var expected = (desc ? rows.OrderByDescending(key) : rows.OrderBy(key)).ThenBy(x => x.Id);
        string query = $"Search={marker}&SortBy={field}&SortDirection={direction}&PageSize=2";

        // Act
        var first = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>("/api/users/staff?" + query);
        var second = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>("/api/users/staff?" + query + "&Page=2");
        var empty = await client.GetFromJsonAsync<PagedResponse<StaffUserResponse>>("/api/users/staff?" + query + "&Page=3");

        // Assert
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotNull(empty);
        Assert.Equal(expected.Select(x => x.Id), first.Items.Concat(second.Items).Select(x => x.Id));
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(3, empty.TotalCount);
        Assert.Empty(empty.Items);
        Assert.True(empty.HasPreviousPage);
        Assert.False(empty.HasNextPage);
    }

    [Fact]
    public async Task Query_OnDeletedFlagOmittedOrFalse_ExcludesDeletedAccounts()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.DeletedAt = DateTime.UtcNow;
            await arrange.SaveChangesAsync();
        }
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");

        // Act
        var omitted = await staff.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?id={actor.Id}");
        var explicitFalse = await staff.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?id={actor.Id}&IsDeleted=false");
        var deletedOnly = await staff.GetFromJsonAsync<PagedResponse<StaffUserResponse>>($"/api/users/staff?id={actor.Id}&IsDeleted=true");

        // Assert
        Assert.NotNull(omitted);
        Assert.NotNull(explicitFalse);
        Assert.NotNull(deletedOnly);
        Assert.Empty(omitted.Items);
        Assert.Empty(explicitFalse.Items);
        Assert.Equal(0, omitted.TotalCount);
        Assert.Equal(0, explicitFalse.TotalCount);
        var deleted = Assert.Single(deletedOnly.Items);
        Assert.True(deleted.IsDeleted);
        Assert.Null(deleted.Email);
        Assert.Null(deleted.Roles);
    }

    [Fact]
    public async Task Query_OnInterleavedUserDeletion_ReturnsCountFromEarlierRead()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        var gate = new AsyncGate();
        int armed = 1;
        _query.BeforeRead = sql => sql.Contains("\"AspNetUsers\"", StringComparison.Ordinal) && sql.Contains("LIMIT", StringComparison.Ordinal)
            && sql.Contains("ORDER BY", StringComparison.Ordinal) && Interlocked.Exchange(ref armed, 0) == 1 ? gate.EnterAsync() : Task.CompletedTask;

        // Act
        var response = staff.GetFromJsonAsync<PagedResponse<StaffUserResponse>>("/api/users/staff?Search=" + actor.UserName);
        try
        {
            await gate.Arrived;
            Assert.False(response.IsCompleted);
            using var deletion = await staff.DeleteAsync("/api/users/" + actor.Id);
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        var page = await response;

        // Assert
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        Assert.Empty(page.Items);
    }
}
