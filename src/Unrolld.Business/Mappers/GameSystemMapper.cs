using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameSystemMapper
{
    public static List<GameSystemLink> ToEntities(this IReadOnlyList<GameSystemLinkRequest?>? links) =>
        links?.Select(link => new GameSystemLink
        {
            Id = Guid.NewGuid(),
            Name = link!.Name,
            Url = link.Url,
        }).ToList() ?? [];

    public static GameSystemResponse ToResponse(this GameSystem entity, bool includeDeletionTime = false)
        => Map(entity, includeDeletionTime
            ? new GameSystemRecoveryResponse { DeletedAt = entity.DeletedAt }
            : new GameSystemResponse());

    public static GameSystemDetailResponse ToDetailResponse(this GameSystem entity,
        IReadOnlyList<StoredFileAttachmentResponse> attachments) =>
        Map(entity, new GameSystemDetailResponse { Attachments = attachments });

    private static TResponse Map<TResponse>(GameSystem entity, TResponse response) where TResponse : GameSystemResponse
    {
        response.Id = entity.Id;
        response.Name = entity.Name;
        response.Description = entity.Description;
        response.Links = entity.Links.Select(link => new GameSystemLinkResponse
        {
            Name = link.Name,
            Url = link.Url,
        }).ToList();
        response.LogoId = entity.LogoId;
        response.ArtworkId = entity.ArtworkId;
        response.CreatedAt = entity.CreatedAt;
        return response;
    }
}
