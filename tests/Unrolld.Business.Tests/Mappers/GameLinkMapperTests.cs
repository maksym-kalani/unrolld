using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class GameLinkMapperTests
{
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
