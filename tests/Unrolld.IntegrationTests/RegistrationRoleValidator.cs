using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.IntegrationTests;

internal sealed class RegistrationRoleValidator(AppDbContext db) : IUserValidator<AppUser>
{
    /// <inheritdoc />
    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user) =>
        Task.FromResult(db.ChangeTracker.Entries<AppUserRole>().Any(x => x.State == EntityState.Added)
            ? IdentityResult.Failed(new IdentityError
            {
                Code = "InjectedMembershipRejection",
                Description = "injected-membership-result-rejection"
            })
            : IdentityResult.Success);
}
