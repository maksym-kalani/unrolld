using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameMapper
{
    public static GameResponse ToResponse(this Game entity, bool includeDeletionTime = false)
        => Map(entity, includeDeletionTime
            ? new GameRecoveryResponse { DeletedAt = entity.DeletedAt }
            : new GameResponse());

    public static GameDetailResponse ToDetailResponse(this Game entity,
        IReadOnlyList<StoredFileAttachmentResponse> attachments) =>
        Map(entity, new GameDetailResponse { Attachments = attachments });

    private static TResponse Map<TResponse>(Game entity, TResponse response) where TResponse : GameResponse
    {
        response.Id = entity.Id;
        response.Name = entity.Name;
        response.Description = entity.Description;
        response.Links = entity.Links.Select(link => link.ToResponse()).ToList();
        response.Tags = entity.Tags.Select(tag => tag.Value).ToArray();
        response.LogoId = entity.LogoId;
        response.ArtworkId = entity.ArtworkId;
        response.CreatedAt = entity.CreatedAt;
        return response;
    }
}
