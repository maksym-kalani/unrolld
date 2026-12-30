using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameMapper
{
    public static Game ToEntity(this CreateGameRequest request) => new()
    {
        Name = request.Name,
        Description = request.Description,
        CreatedAt = DateTime.UtcNow,
        Links = (request.Links ?? []).Select(link => link!.ToEntity()).ToList(),
        Tags = (request.Tags ?? []).Select(value => new GameTag { Value = value }).ToList(),
    };

    public static void ApplyContent(this Game entity, UpdateGameRequest request)
    {
        entity.Name = request.Name;
        entity.Description = request.Description;
        entity.Links.Clear();
        foreach (var link in request.Links ?? [])
            entity.Links.Add(link!.ToEntity());
    }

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
