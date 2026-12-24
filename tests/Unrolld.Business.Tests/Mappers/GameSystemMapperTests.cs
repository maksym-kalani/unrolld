using Unrolld.Business.Mappers;
using Unrolld.Business.Models.GameSystem;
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
            Links = [new() { Id = Guid.NewGuid(), Name = "  Rules  ", Url = "HTTPS://Example.TEST/Rules%20Book" }],
            Tags = [new() { Value = " Sci-fi " }, new() { Value = "Horror" }],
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
        var sourceLink = Assert.Single(entity.Links);
        var link = Assert.Single(result.Links);
        Assert.Equal(sourceLink.Name, link.Name);
        Assert.Equal(sourceLink.Url, link.Url);
        Assert.Collection(result.Tags,
            value => Assert.Equal(" Sci-fi ", value),
            value => Assert.Equal("Horror", value));
        Assert.Equal(entity.LogoId, result.LogoId);
        Assert.Equal(entity.ArtworkId, result.ArtworkId);
        Assert.Equal(entity.CreatedAt, result.CreatedAt);
    }

    [Fact]
    public void ToResponse_OnDetailAndRecovery_MapsLinks()
    {
        var entity = new GameSystem
        {
            Name = "System",
            Links = [new() { Name = "Reference", Url = "https://example.test" }],
            Tags = [new() { Value = "Tabletop" }]
        };

        var detail = entity.ToDetailResponse([]);
        var recovery = entity.ToResponse(includeDeletionTime: true);

        Assert.Equal("Reference", Assert.Single(detail.Links).Name);
        Assert.Equal("https://example.test", Assert.Single(recovery.Links).Url);
        Assert.Equal("Tabletop", Assert.Single(detail.Tags));
        Assert.Equal("Tabletop", Assert.Single(recovery.Tags));
    }
}
