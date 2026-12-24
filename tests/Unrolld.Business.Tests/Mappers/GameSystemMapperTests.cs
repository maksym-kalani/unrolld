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
        var link = Assert.Single(result.Links);
        Assert.Equal(entity.Links[0].Name, link.Name);
        Assert.Equal(entity.Links[0].Url, link.Url);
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
            Links = [new() { Name = "Reference", Url = "https://example.test" }]
        };

        var detail = entity.ToDetailResponse([]);
        var recovery = entity.ToResponse(includeDeletionTime: true);

        Assert.Equal("Reference", Assert.Single(detail.Links).Name);
        Assert.Equal("https://example.test", Assert.Single(recovery.Links).Url);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToEntities_OnNullOrEmpty_ReturnsEmptyCollection(bool nullCollection)
    {
        IReadOnlyList<GameSystemLinkRequest?>? links = nullCollection ? null : [];

        Assert.Empty(links.ToEntities());
    }

    [Fact]
    public void ToEntities_OnLinks_AssignsDistinctKeysAndPreservesText()
    {
        IReadOnlyList<GameSystemLinkRequest?> links =
            [new() { Name = "  Rules  ", Url = "HTTPS://Example.TEST/Rules%20Book" }];

        var first = Assert.Single(links.ToEntities());
        var second = Assert.Single(links.ToEntities());

        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(links[0]!.Name, first.Name);
        Assert.Equal(links[0]!.Url, first.Url);
    }
}
