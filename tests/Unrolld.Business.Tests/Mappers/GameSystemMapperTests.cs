using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public class GameSystemMapperTests
{
    [Fact]
    public void ToResponse_OnEntity_MapsAllFields()
    {
        // Arrange
        var entity = new GameSystem
        {
            Id = Guid.NewGuid(),
            Name = "D&D 5e",
            Description = "Fantasy RPG",
            LogoId = Guid.NewGuid(),
            ArtworkId = Guid.NewGuid(),
            CreatedAt = new DateTime(2025, 1, 15, 10, 30, 0, DateTimeKind.Utc),
        };

        // Act
        var result = entity.ToResponse();

        // Assert
        Assert.Equal(entity.Id, result.Id);
        Assert.Equal(entity.Name, result.Name);
        Assert.Equal(entity.Description, result.Description);
        Assert.Equal(entity.LogoId, result.LogoId);
        Assert.Equal(entity.ArtworkId, result.ArtworkId);
        Assert.Equal(entity.CreatedAt, result.CreatedAt);
    }
}
