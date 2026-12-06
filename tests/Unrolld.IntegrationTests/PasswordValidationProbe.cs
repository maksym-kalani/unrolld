using Microsoft.AspNetCore.Identity;
using Unrolld.Data.Entities;

namespace Unrolld.IntegrationTests;

internal sealed class PasswordValidationProbe : IPasswordValidator<AppUser>
{
    public Func<Task>? BeforeValidation { get; set; }

    /// <inheritdoc />
    public async Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        if (BeforeValidation is { } callback)
            await callback();
        return IdentityResult.Success;
    }
}
