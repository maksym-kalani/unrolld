using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameSystemMapper
{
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
        response.Links = entity.Links.Select(link => link.ToResponse()).ToList();
        response.Tags = entity.Tags.Select(tag => tag.Value).ToArray();
        response.LogoId = entity.LogoId;
        response.ArtworkId = entity.ArtworkId;
        response.CreatedAt = entity.CreatedAt;
        return response;
    }
}
