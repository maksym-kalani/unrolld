using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameSystemMapper
{
    public static GameSystemResponse ToResponse(this GameSystem entity, bool includeDeletionTime = false)
    {
        var response = includeDeletionTime
            ? new GameSystemRecoveryResponse { DeletedAt = entity.DeletedAt }
            : new GameSystemResponse();
        response.Id = entity.Id;
        response.Name = entity.Name;
        response.Description = entity.Description;
        response.CoverImageUrl = entity.CoverImageUrl;
        response.CreatedAt = entity.CreatedAt;
        return response;
    }
}
