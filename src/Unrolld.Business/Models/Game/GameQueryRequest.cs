using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Game;

public class GameQueryRequest : PagedRequest
{
    [NoNullByte]
    public string? Name { get; set; }

    public string[]? Tags { get; set; }

    [Range(1, long.MaxValue)]
    public long? FavoriteUserId { get; set; }

    [Range(1, long.MaxValue)]
    public long? WishlistUserId { get; set; }

    [EnumDataType(typeof(GameState))]
    public GameState State { get; set; }
}
