using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameLinkMapper
{
    public static GameLinkResponse ToResponse(this GameLink entity) => new()
    {
        Name = entity.Name,
        Url = entity.Url,
    };
}
