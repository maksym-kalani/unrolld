using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystem;

public class GameSystemQueryRequest : PagedRequest
{
    [NoNullByte]
    public string? Name { get; set; }
}
