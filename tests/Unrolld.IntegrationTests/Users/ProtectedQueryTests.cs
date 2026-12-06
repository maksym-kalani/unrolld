using System.Net;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class ProtectedQueryTests : IntegrationTestBase
{
    private readonly QueryProbe _query = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_query);

    [Theory]
    [InlineData("Role=User")]
    [InlineData("rOlE=")]
    [InlineData("Roles=%20%20")]
    [InlineData("Role=User&Role=Admin")]
    [InlineData("IsBanned=false")]
    [InlineData("isbanned=")]
    [InlineData("ISBANNED=%20")]
    [InlineData("IsBanned=invalid")]
    [InlineData("IsBanned=false&IsBanned=invalid")]
    [InlineData("IsDeleted=false")]
    [InlineData("isDELETED=")]
    [InlineData("IsDeleted=%20")]
    [InlineData("IsDeleted=invalid&IsDeleted=false")]
    [InlineData("Email=")]
    [InlineData("eMaIl=%20")]
    [InlineData("Email=first&Email=second")]
    [InlineData("Status=false")]
    [InlineData("AccountStatus=active")]
    [InlineData("ActiveOnly=false")]
    [InlineData("LockoutEnd=")]
    [InlineData("Service=")]
    [InlineData("sErViCeId=invalid")]
    [InlineData("ServiceFilters=%20")]
    [InlineData("IsService=false")]
    [InlineData("IsServiceAccount=false")]
    [InlineData("ServiceAccount=")]
    [InlineData("BanStatus=")]
    [InlineData("DeletionStatus=false")]
    [InlineData("IncludeDeleted=false")]
    [InlineData("DeletedOnly=false")]
    [InlineData("DeletedAt=")]
    [InlineData("IsStaff=false")]
    [InlineData("IsAdmin=true")]
    [InlineData("SortBy=Email")]
    [InlineData("SortBy=%20eMaIl%20")]
    [InlineData("SortBy=Role")]
    [InlineData("SortBy=Roles")]
    [InlineData("SortBy=IsBanned")]
    [InlineData("SortBy=IsDeleted")]
    [InlineData("SortBy=Status")]
    [InlineData("SortBy=ServiceId")]
    [InlineData("SortBy=UserName&SortBy=Email")]
    [InlineData("SortBy=Email&SortBy=UserName")]
    [InlineData("SortBy=UserName&SortBy=IsService")]
    [InlineData("SortBy=CreatedAt&sOrTbY=%20rOlEs%20")]
    [InlineData("SortBy=unknown&SortBy=IsDeleted")]
    [InlineData("SortBy=&SortBy=Service")]
    [InlineData("request.Role=User")]
    [InlineData("filters[IsDeleted]=false")]
    [InlineData("request.SortBy=UserName&request.SortBy=%20Email%20")]
    public async Task Query_OnProtectedInput_RejectsBeforeInvalidPublicInputAndDirectoryReads(string query)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        int directoryReads = 0;
        _query.BeforeRead = sql =>
        {
            if (sql.Contains("count(*)", StringComparison.Ordinal)
                || sql.Contains("OFFSET", StringComparison.Ordinal))
                Interlocked.Increment(ref directoryReads);
            return Task.CompletedTask;
        };
        string invalidPublicInput = "&Page=invalid&SortDirection=invalid&Search=%00&Search=" + new string('x', 257);

        // Act
        using var response = await client.GetAsync("/api/users?" + query + invalidPublicInput);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal(0, directoryReads);
    }

    public static TheoryData<string> InvalidPublicInputs => new()
    {
        "Page=invalid", "Page=0", "SortDirection=invalid", "SortDirection=99", "Search=%00",
        "Search=" + new string('x', 257),
    };

    [Theory]
    [MemberData(nameof(InvalidPublicInputs))]
    public async Task Query_OnProtectedFilterWithInvalidPublicControl_PreservesForbiddenPriority(string invalid)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        int directoryReads = 0;
        _query.BeforeRead = sql =>
        {
            if (sql.Contains("count(*)", StringComparison.Ordinal)
                || sql.Contains("OFFSET", StringComparison.Ordinal))
                Interlocked.Increment(ref directoryReads);
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.GetAsync("/api/users?IsBanned=false&" + invalid);

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal(0, directoryReads);
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Moderator")]
    [InlineData("Admin")]
    public async Task Query_OnProtectedInputWithValidControls_RejectsEveryOrdinaryCaller(string role)
    {
        // Arrange
        using var client = await Environment.CreateAuthenticatedClientAsync(role);
        int directoryReads = 0;
        _query.BeforeRead = sql =>
        {
            if (sql.Contains("count(*)", StringComparison.Ordinal)
                || sql.Contains("OFFSET", StringComparison.Ordinal))
                Interlocked.Increment(ref directoryReads);
            return Task.CompletedTask;
        };

        // Act
        using var response = await client.GetAsync("/api/users?IsDeleted=false&SortBy=UserName&SortBy=Email");

        // Assert
        await HttpAssert.ProblemAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal(0, directoryReads);
    }
}
