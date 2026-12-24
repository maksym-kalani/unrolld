using Unrolld.Business.Models.GameSystem;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

public static class GameSystemLinkMapper
{
    public static GameSystemLinkResponse ToResponse(this GameSystemLink entity) => new()
    {
        Name = entity.Name,
        Url = entity.Url,
    };
}
