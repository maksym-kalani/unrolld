using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Bans;

public class BanQueryRequest : PagedRequest
{
    [NoNullByte]
    public string? TargetUserId { get; set; }

    [NoNullByte]
    public string? IssuerUserId { get; set; }

    public bool ActiveOnly { get; set; }
}
