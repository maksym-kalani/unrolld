using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Unrolld.Data.Entities;

namespace Unrolld.Data;

public sealed class AccountUserStore(AppDbContext context, IdentityErrorDescriber describer)
    : UserStore<AppUser, IdentityRole, AppDbContext, string, IdentityUserClaim<string>, AppUserRole,
        IdentityUserLogin<string>, IdentityUserToken<string>, IdentityRoleClaim<string>>(context, describer)
{
    /// <inheritdoc />
    public override async Task<IdentityResult> UpdateAsync(AppUser user, CancellationToken cancellationToken = default)
    {
        var result = await base.UpdateAsync(user, cancellationToken);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
                throw new DbUpdateConcurrencyException();
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
        }
        return result;
    }
}
