using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Unrolld.Business.Interfaces;

namespace Unrolld.Api.Auth;

public class AuthContext(IHttpContextAccessor httpContextAccessor) : IAuthContext
{
    /// <inheritdoc />
    public string? UserId =>
        httpContextAccessor.HttpContext?.User.FindFirstValue(JwtRegisteredClaimNames.Sub);

    /// <inheritdoc />
    public bool HasRole(string role) =>
        httpContextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true } principal
        && principal.IsInRole(role);
}
