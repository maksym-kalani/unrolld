using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameLinkMapper
{
    public static GameLink ToEntity(this GameLinkRequest request) => new()
    {
        Name = request.Name,
        Url = request.Url,
    };

    public static GameLinkResponse ToResponse(this GameLink entity) => new()
    {
        Name = entity.Name,
        Url = entity.Url,
    };
}
