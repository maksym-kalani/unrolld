using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Bans;

public class BanQueryRequest : PagedRequest
{
    [NoNullByte]
    public string? UserId { get; set; }

    [NoNullByte]
    public string? BannedByUserId { get; set; }

    public bool ActiveOnly { get; set; }
}
