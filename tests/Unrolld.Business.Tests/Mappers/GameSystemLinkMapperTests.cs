using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class GameSystemLinkMapperTests
{
    [Fact]
    public void ToResponse_OnEntity_MapsPublicFields()
    {
        var entity = new GameSystemLink
        {
            Id = Guid.NewGuid(),
            GameSystemId = Guid.NewGuid(),
            Name = "  Rules  ",
            Url = "HTTPS://Example.TEST/Rules%20Book",
        };

        var result = entity.ToResponse();

        Assert.Equal(entity.Name, result.Name);
        Assert.Equal(entity.Url, result.Url);
    }
}
