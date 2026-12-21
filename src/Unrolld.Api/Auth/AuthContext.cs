using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Unrolld.Business.Constants;
using Unrolld.Business.Interfaces;

namespace Unrolld.Api.Auth;

public class AuthContext(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorization) : IAuthContext
{
    /// <inheritdoc />
    public string? UserId =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(JwtRegisteredClaimNames.Sub);

    /// <inheritdoc />
    public string? SecurityStamp =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(StringConstants.SecurityStampClaim);

    /// <inheritdoc />
    public async Task<bool> IsAuthorizedAsync(string policy) =>
        httpContextAccessor.HttpContext?.User is { } user
        && user.Identities.Any(identity => identity.IsAuthenticated)
        && (await authorization.AuthorizeAsync(user, policy)).Succeeded;
}
