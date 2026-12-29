using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Unrolld.Business.Constants;
using Unrolld.Business.Interfaces;

namespace Unrolld.Api.Auth;

public class AuthContext(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorization) : IAuthContext
{
    /// <inheritdoc />
    public long? UserId =>
        long.TryParse(httpContextAccessor.HttpContext?.User.FindFirstValue(JwtRegisteredClaimNames.Sub),
            NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;

    /// <inheritdoc />
    public string? SecurityStamp =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(StringConstants.SecurityStampClaim);

    /// <inheritdoc />
    public async Task<bool> IsAuthorizedAsync(string policy) =>
        httpContextAccessor.HttpContext?.User is { } user
        && user.Identities.Any(identity => identity.IsAuthenticated)
        && (await authorization.AuthorizeAsync(user, policy)).Succeeded;
}
