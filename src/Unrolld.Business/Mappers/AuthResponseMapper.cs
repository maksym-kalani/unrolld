using Unrolld.Business.Models.Auth;

namespace Unrolld.Business.Mappers;

internal static class AuthResponseMapper
{
    public static AuthResponse ToResponse(string accessToken, string refreshToken, DateTime expiresAt) => new()
    {
        AccessToken = accessToken,
        RefreshToken = refreshToken,
        ExpiresAt = expiresAt
    };
}
