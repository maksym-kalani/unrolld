using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Bans;

public class BanQueryRequest : PagedRequest
{
    [Range(1, long.MaxValue)]
    public long? UserId { get; set; }

    [Range(1, long.MaxValue)]
    public long? BannedByUserId { get; set; }

    public bool ActiveOnly { get; set; }
}
