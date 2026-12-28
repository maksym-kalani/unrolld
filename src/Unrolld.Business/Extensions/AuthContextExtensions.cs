using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Extensions;

internal static class AuthContextExtensions
{
    public static string GetUserIdOrThrow(this IAuthContext authContext) =>
        authContext.UserId
        ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken);
}
