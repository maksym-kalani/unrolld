using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class StoredFileStartupTests : IntegrationTestBase
{
    [Fact]
    public async Task Swagger_OnDevelopmentHost_DescribesMultipartFileBinding()
    {
        // Arrange
        Environment.Settings["environment"] = "Development";
        await Environment.RestartAsync();
        using var client = Environment.CreateClient();

        // Act
        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await response.Content.ReadFromJsonAsync<JsonElement>();
        var upload = document.GetProperty("paths").GetProperty("/api/users/me/profile-picture").GetProperty("post");
        Assert.False(document.GetProperty("paths").TryGetProperty("/api/users/me/pfp", out _));
        var schema = upload.GetProperty("requestBody").GetProperty("content").GetProperty("multipart/form-data").GetProperty("schema");
        Assert.Equal("binary", schema.GetProperty("properties").GetProperty("file").GetProperty("format").GetString());
    }

    [Fact]
    public async Task Startup_OnMissingUploadDirectory_FailsWithoutCreatingIt()
    {
        // Arrange
        var missing = Path.Combine(Environment.KeyDirectory, "missing-uploads");
        Environment.Settings["FileStorage:RootPath"] = missing;

        // Act
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(Environment.RestartAsync);

        // Assert
        Assert.Contains("FileStorage:RootPath must be an existing absolute directory.", failure.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public async Task Startup_OnUploadDirectoryLinkedIntoWebRoot_RejectsIt()
    {
        // Arrange
        var webRoot = Directory.CreateDirectory(Path.Combine(Environment.KeyDirectory, "web"));
        var uploads = webRoot.CreateSubdirectory("uploads");
        var link = Directory.CreateSymbolicLink(Path.Combine(Environment.KeyDirectory, "alias"), uploads.FullName);
        Environment.Settings["webroot"] = webRoot.FullName;
        Environment.Settings["FileStorage:RootPath"] = link.FullName;

        // Act
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(Environment.RestartAsync);

        // Assert
        Assert.Contains("FileStorage:RootPath must be outside the web root.", failure.Message, StringComparison.Ordinal);
        Assert.Empty(uploads.EnumerateFileSystemInfos());
    }
}
