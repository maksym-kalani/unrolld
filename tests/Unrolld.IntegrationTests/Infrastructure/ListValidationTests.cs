using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class ListValidationTests : IntegrationTestBase
{
    private readonly QueryProbe _probe = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_probe);

    public static TheoryData<string, string> InvalidQueries
    {
        get
        {
            var data = new TheoryData<string, string>();
            string[] common = ["Page=invalid", "Page=0", "Page=-1", "PageSize=0", "PageSize=101", "SortDirection=99", "SortDirection=invalid&SortBy=", "SortBy=%00", "SortBy=unknown", "SortBy=%20CreatedAt%20", "Page=2147483647&PageSize=100"];
            foreach (string route in new[] { "users/staff", "bans" })
                foreach (string query in common)
                    data.Add(route, query);
            data.Add("users/staff", "Search=%00");
            data.Add("users/staff", "Role=%00");
            data.Add("users/staff", "IsBanned=invalid");
            data.Add("users/staff", "IsDeleted=invalid");
            data.Add("bans", "TargetUserId=%00");
            data.Add("bans", "IssuerUserId=%00");
            data.Add("bans", "ActiveOnly=invalid");
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(InvalidQueries))]
    public async Task Query_OnInvalidStaffListInput_ReturnsUniformProblemWithoutWrites(string route, string query)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("Admin");
        int counts = 0;
        _probe.BeforeRead = sql =>
        {
            if (sql.Contains("count(*)", StringComparison.Ordinal))
                Interlocked.Increment(ref counts);
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.GetAsync($"/api/{route}?{query}");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        bool afterCount = query.StartsWith("Page=2147483647", StringComparison.Ordinal)
            || query.StartsWith("SortBy=unknown", StringComparison.Ordinal)
            || query.StartsWith("SortBy=%20", StringComparison.Ordinal);
        if (!afterCount)
            Assert.Equal(0, counts);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(db.UserBans.AsNoTracking());
    }

    [Theory]
    [InlineData("Search", 256, HttpStatusCode.OK)]
    [InlineData("Search", 257, HttpStatusCode.BadRequest)]
    [InlineData("Role", 256, HttpStatusCode.OK)]
    [InlineData("Role", 257, HttpStatusCode.BadRequest)]
    public async Task Query_OnDirectoryTextBoundary_ValidatesMappedLength(string field, int length, HttpStatusCode expected)
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");

        // Act
        using var response = await staff.GetAsync($"/api/users/staff?{field}={new string('x', length)}");

        // Assert
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.BadRequest)
            await HttpAssert.ProblemAsync(response, expected);
    }
}
