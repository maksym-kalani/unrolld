using Microsoft.AspNetCore.Identity;

namespace Unrolld.Data.Entities;

public sealed class AppUserClaim : IdentityUserClaim<long>
{
    public new long Id { get; set; }
}
