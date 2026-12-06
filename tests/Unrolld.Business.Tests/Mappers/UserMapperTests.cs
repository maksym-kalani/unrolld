using System.Text.Json;
using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class UserMapperTests
{
    [Theory]
    [InlineData("alice")]
    [InlineData(null)]
    public void ToResponse_OnEntity_MapsOnlyOrdinaryFields(string? userName)
    {
        // Arrange
        var entity = new AppUser
        {
            Id = "account",
            UserName = userName,
            Email = "private@example.test",
            CreatedAt = DateTime.UnixEpoch,
        };

        // Act
        var result = entity.ToResponse();

        // Assert
        Assert.Equal(entity.Id, result.Id);
        Assert.Equal(userName ?? string.Empty, result.UserName);
        Assert.Equal(entity.CreatedAt, result.CreatedAt);
        var json = JsonSerializer.SerializeToElement(result);
        string[] keys = ["CreatedAt", "Id", "UserName"];
        Assert.Equal(keys,
            json.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
    }
}
