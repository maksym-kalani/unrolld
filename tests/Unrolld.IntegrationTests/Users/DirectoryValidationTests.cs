using System.Net;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class DirectoryValidationTests : IntegrationTestBase
{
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
