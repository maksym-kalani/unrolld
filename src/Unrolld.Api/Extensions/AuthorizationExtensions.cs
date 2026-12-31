using Unrolld.Business.Models.Auth;

namespace Unrolld.Api.Extensions;

public static class AuthorizationExtensions
{
    public static IServiceCollection AddAuthorizationPolicies(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(AppPolicies.RequireAdmin, policy =>
                policy.RequireRole(AppRoles.Admin))
            .AddPolicy(AppPolicies.RequireModerator, policy =>
                policy.RequireRole(AppRoles.Admin, AppRoles.Moderator))
            .AddPolicy(AppPolicies.RequireUser, policy =>
                policy.RequireRole(AppRoles.Admin, AppRoles.Moderator, AppRoles.User));

        return services;
    }
}
