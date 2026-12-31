using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class GameLinkMapperTests
{
    [Fact]
    public void ToEntity_OnRequest_MapsExactValuesWithGeneratedKeysUnset()
    {
        // Arrange
        var request = new GameLinkRequest { Name = "  Rules  ", Url = "HTTPS://Example.TEST/Rules%20Book" };

        // Act
        var result = request.ToEntity();

        // Assert
        Assert.Equal(request.Name, result.Name);
        Assert.Equal(request.Url, result.Url);
        Assert.Equal(0L, result.Id);
        Assert.Equal(0L, result.GameId);
    }

    [Fact]
    public void ToResponse_OnEntity_MapsPublicFields()
    {
        var entity = new GameLink
        {
            Id = 201L,
            GameId = 202L,
            Name = "  Rules  ",
            Url = "HTTPS://Example.TEST/Rules%20Book",
        };

        var result = entity.ToResponse();

        Assert.Equal(entity.Name, result.Name);
        Assert.Equal(entity.Url, result.Url);
    }
}
