using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Users;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class OrdinaryDirectoryTests : IntegrationTestBase
{
    [Theory]
    [InlineData("username", 1)]
    [InlineData("email", 0)]
    [InlineData("spaces", 0)]
    [InlineData("unicode", 1)]
    [InlineData("percent", 1)]
    [InlineData("underscore", 1)]
    [InlineData("backslash", 1)]
    public async Task Query_OnSearch_MatchesOnlyLiteralUserNamesAndExcludesDeleted(string category, int expected)
    {
        // Arrange
        var target = await Environment.CreateActorAsync("Moderator");
        var deleted = await Environment.CreateActorAsync("User");
        var decoy = await Environment.CreateActorAsync("User");
        string marker = Guid.NewGuid().ToString("N");
        string name = "directory_ж%_\\_" + marker;
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == target.Id);
            user.UserName = name;
            user.Email = "emailmatch" + marker + "@example.test";
            var removed = await arrange.Users.SingleAsync(x => x.Id == deleted.Id);
            removed.UserName = "deleted_" + name;
            removed.Email = user.Email;
            removed.DeletedAt = DateTime.UtcNow;
            var other = await arrange.Users.SingleAsync(x => x.Id == decoy.Id);
            other.UserName = "directory_жXYxx_" + marker;
            await arrange.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        string search = category switch
        {
            "username" => "DIRECTORY_ж%_\\_" + marker.ToUpperInvariant(),
            "email" => "emailmatch" + marker,
            "spaces" => " " + name + " ",
            "unicode" => "ж%_\\_" + marker,
            "percent" => "%_\\_" + marker,
            "underscore" => "_\\_" + marker,
            _ => "\\_" + marker,
        };

        // Act
        var page = await client.GetFromJsonAsync<PagedResponse<UserResponse>>(
            "/api/users?Search=" + Uri.EscapeDataString(search));

        // Assert
        Assert.NotNull(page);
        Assert.Equal(expected, page.TotalCount);
        Assert.Equal(expected, page.Items.Count);
        if (expected == 1)
            Assert.Equal(target.Id, Assert.Single(page.Items).Id);
    }

    [Theory]
    [InlineData("UserName", "Asc")]
    [InlineData("username", "Desc")]
    [InlineData("CreatedAt", "Asc")]
    [InlineData("createdat", "Desc")]
    [InlineData("", "Desc")]
    public async Task Query_OnVisibleSorts_ReturnsStablePagesAndTotals(string sort, string direction)
    {
        // Arrange
        string marker = Guid.NewGuid().ToString("N");
        var rows = new List<(string Id, string Name)>();
        DateTime created = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (string suffix in new[] { "b", "a", "c" })
        {
            var actor = await Environment.CreateActorAsync("User");
            await using var arrange = Environment.CreateDbContext();
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.UserName = marker + suffix;
            user.CreatedAt = created;
            await arrange.SaveChangesAsync();
            rows.Add((actor.Id, user.UserName));
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var ordered = (sort.ToUpperInvariant(), direction) switch
        {
            ("CREATEDAT", _) => rows.OrderBy(x => x.Id, StringComparer.Ordinal),
            (not "", "Desc") => rows.OrderByDescending(x => x.Name, StringComparer.Ordinal),
            _ => rows.OrderBy(x => x.Name, StringComparer.Ordinal),
        };
        string query = $"/api/users?Search={marker}&SortBy={sort}&SortDirection={direction}&PageSize=2";

        // Act
        var first = await client.GetFromJsonAsync<PagedResponse<UserResponse>>(query);
        var second = await client.GetFromJsonAsync<PagedResponse<UserResponse>>(query + "&Page=2");
        var empty = await client.GetFromJsonAsync<PagedResponse<UserResponse>>(query + "&Page=3");

        // Assert
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotNull(empty);
        Assert.Equal(ordered.Select(x => x.Id), first.Items.Concat(second.Items).Select(x => x.Id));
        Assert.Equal(3, first.TotalCount);
        Assert.Equal(3, empty.TotalCount);
        Assert.Empty(empty.Items);
        Assert.True(empty.HasPreviousPage);
        Assert.False(empty.HasNextPage);
    }

    [Theory]
    [InlineData("Asc")]
    [InlineData("Desc")]
    public async Task Query_OnDistinctCreatedAt_SortsByTimestampInRequestedDirection(string direction)
    {
        string marker = Guid.NewGuid().ToString("N");
        var ids = new List<string>();
        for (int i = 0; i < 3; i++)
            ids.Add((await Environment.CreateActorAsync("User")).Id);
        ids.Sort(StringComparer.Ordinal);
        DateTime created = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var rows = new[]
        {
            (Id: ids[0], Name: marker + "c", CreatedAt: created.AddDays(1)),
            (Id: ids[1], Name: marker + "a", CreatedAt: created.AddDays(2)),
            (Id: ids[2], Name: marker + "b", CreatedAt: created),
        };
        await using (var arrange = Environment.CreateDbContext())
        {
            foreach (var row in rows)
            {
                var user = await arrange.Users.SingleAsync(x => x.Id == row.Id);
                user.UserName = row.Name;
                user.CreatedAt = row.CreatedAt;
            }
            await arrange.SaveChangesAsync();
        }
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        string[] expected = direction == "Asc"
            ? [ids[2], ids[0], ids[1]]
            : [ids[1], ids[0], ids[2]];

        var page = await client.GetFromJsonAsync<PagedResponse<UserResponse>>(
            $"/api/users?Search={marker}&SortBy=CreatedAt&SortDirection={direction}");

        Assert.NotNull(page);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(expected, page.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task Query_OnBlankSearch_PreservesDefaultPageAndExcludesDeletedTotals()
    {
        // Arrange
        var deleted = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var db = Environment.CreateDbContext();
        var user = await db.Users.SingleAsync(x => x.Id == deleted.Id);
        user.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        int expected = await db.Users.AsNoTracking().CountAsync(x => x.DeletedAt == null);

        // Act
        var omitted = await client.GetFromJsonAsync<PagedResponse<UserResponse>>("/api/users");
        var blank = await client.GetFromJsonAsync<PagedResponse<UserResponse>>("/api/users?Search=%20%20");

        // Assert
        Assert.NotNull(omitted);
        Assert.NotNull(blank);
        Assert.Equal(expected, omitted.TotalCount);
        Assert.Equal(expected, blank.TotalCount);
        Assert.Equal(omitted.Items.Select(x => x.Id), blank.Items.Select(x => x.Id));
        Assert.DoesNotContain(blank.Items, x => x.Id == deleted.Id);
        Assert.Equal(1, blank.Page);
        Assert.Equal(20, blank.PageSize);
    }

    [Theory]
    [InlineData("Page=invalid")]
    [InlineData("Page=0")]
    [InlineData("PageSize=0")]
    [InlineData("PageSize=101")]
    [InlineData("SortDirection=invalid")]
    [InlineData("SortDirection=99&SortBy=")]
    [InlineData("Search=%00")]
    [InlineData("SortBy=%00")]
    [InlineData("SortBy=unknown")]
    [InlineData("SortBy=%20CreatedAt%20")]
    [InlineData("Page=2147483647&PageSize=100")]
    public async Task Query_OnInvalidPermittedInput_ReturnsBadRequest(string query)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await client.GetAsync("/api/users?" + query);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(256, HttpStatusCode.OK)]
    [InlineData(257, HttpStatusCode.BadRequest)]
    public async Task Query_OnSearchBoundary_ValidatesLength(int length, HttpStatusCode expected)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        // Act
        using var response = await client.GetAsync("/api/users?Search=" + new string('x', length));

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }
}
