using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystem;

public class GameSystemQueryRequest : PagedRequest
{
    [NoNullByte]
    public string? Name { get; set; }

    public string[]? Tags { get; set; }

    [EnumDataType(typeof(GameSystemState))]
    public GameSystemState State { get; set; }
}
