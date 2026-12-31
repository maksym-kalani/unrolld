using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Users;

public class ReplaceUserProfileLinksRequest
{
    [MaxLength(10)]
    public IReadOnlyList<UserProfileLinkRequest?>? Links { get; set; }
}
