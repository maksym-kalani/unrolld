using Microsoft.AspNetCore.Identity;

namespace Unrolld.Data.Entities;

public class AppUserRole : IdentityUserRole<string>
{
    public User User { get; set; } = null!;
    public IdentityRole Role { get; set; } = null!;
}
