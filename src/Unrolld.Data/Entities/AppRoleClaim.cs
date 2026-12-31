using Microsoft.AspNetCore.Identity;

namespace Unrolld.Data.Entities;

public sealed class AppRoleClaim : IdentityRoleClaim<long>
{
    public new long Id { get; set; }
}
