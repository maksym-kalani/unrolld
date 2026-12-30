using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public class GameMapperTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    public void ToEntity_OnCreate_MapsExactContentAndNewLinks(int linkCount)
    {
        // Arrange
        var links = Enumerable.Range(0, Math.Max(0, linkCount)).Select(index =>
            new GameLinkRequest { Name = $" Link {index} ", Url = $"https://example.test/{index}" }).ToArray();
        var request = new CreateGameRequest { Name = " Game ", Description = " Description ", Links = linkCount < 0 ? null : links };
        var before = DateTime.UtcNow;

        // Act
        var result = request.ToEntity();

        // Assert
        Assert.Equal(request.Name, result.Name);
        Assert.Equal(request.Description, result.Description);
        Assert.InRange(result.CreatedAt, before, DateTime.UtcNow);
        Assert.Equal(0L, result.Id);
        Assert.Equal(links.Select(link => (link.Name, link.Url)), result.Links.Select(link => (link.Name, link.Url)));
        Assert.All(result.Links, link => Assert.Equal(0L, link.Id));
        Assert.Empty(result.Tags);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(2)]
    public void ApplyContent_OnReplacement_ReplacesLinksAndPreservesIdentityTagsAndPictures(int linkCount)
    {
        // Arrange
        var entity = new Game
        {
            Id = 216L,
            Name = "Old",
            Description = "Clear",
            CreatedAt = DateTime.UnixEpoch,
            Links = [new() { Id = 217L, Name = "Old", Url = "https://old.test" }],
            Tags = [new() { Id = 218L, Value = "Keep" }],
            LogoId = 219L,
            ArtworkId = 220L,
        };
        var tags = entity.Tags;
        var links = entity.Links;
        var request = new UpdateGameRequest
        {
            Name = " New ",
            Links = linkCount < 0 ? null : Enumerable.Range(0, linkCount).Select(index =>
                new GameLinkRequest { Name = $" Link {index} ", Url = $"https://example.test/{index}" }).ToArray(),
        };

        // Act
        entity.ApplyContent(request);

        // Assert
        Assert.Equal(" New ", entity.Name);
        Assert.Null(entity.Description);
        Assert.Equal((216L, DateTime.UnixEpoch, (long?)219L, (long?)220L),
            (entity.Id, entity.CreatedAt, entity.LogoId, entity.ArtworkId));
        Assert.Same(tags, entity.Tags);
        Assert.Equal(218L, Assert.Single(entity.Tags).Id);
        Assert.Same(links, entity.Links);
        Assert.Equal((request.Links ?? []).Select(link => (link!.Name, link.Url)),
            entity.Links.Select(link => (link.Name, link.Url)));
        Assert.All(entity.Links, link => Assert.Equal(0L, link.Id));
    }

    [Fact]
    public void ToResponse_OnEntity_MapsAllFields()
    {
        // Arrange
        var entity = new Game
        {
            Id = 210L,
            Name = "D&D 5e",
            Description = "Fantasy RPG",
            Links = [new() { Id = 211L, Name = "  Rules  ", Url = "HTTPS://Example.TEST/Rules%20Book" }],
            Tags = [new() { Value = " Sci-fi " }, new() { Value = "Horror" }],
            LogoId = 212L,
            ArtworkId = 213L,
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
        var entity = new Game
        {
            Name = "Game",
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

    [Fact]
    public void ToResponse_OnRecovery_UsesRecoveryContractAndStoredDeletionTime()
    {
        // Arrange
        var entity = new Game { Id = 214L, Name = "Deleted", DeletedAt = DateTime.UnixEpoch };

        // Act
        var result = entity.ToResponse(includeDeletionTime: true);

        // Assert
        var recovery = Assert.IsType<GameRecoveryResponse>(result);
        Assert.Equal(entity.DeletedAt, recovery.DeletedAt);
        Assert.Equal(entity.Id, recovery.Id);
    }

    [Fact]
    public void ToDetailResponse_OnAttachmentsAndEmptyCollections_RetainsSelectedAttachments()
    {
        // Arrange
        var entity = new Game { Name = "Game" };
        Unrolld.Business.Models.StoredFiles.StoredFileAttachmentResponse[] attachments = [new() { Id = 215L, FileName = "rules.pdf", Size = 42 }];

        // Act
        var result = entity.ToDetailResponse(attachments);

        // Assert
        Assert.Same(attachments, result.Attachments);
        Assert.Empty(result.Links);
        Assert.Empty(result.Tags);
    }
}
