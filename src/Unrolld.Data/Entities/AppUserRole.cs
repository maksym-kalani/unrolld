using Microsoft.AspNetCore.Identity;

namespace Unrolld.Data.Entities;

public class AppUserRole : IdentityUserRole<long>
{
    public User User { get; set; } = null!;
    public IdentityRole<long> Role { get; set; } = null!;
}
