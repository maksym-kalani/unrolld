using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Unrolld.Business.Configuration;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests.Services;

public class ServiceRequestBoundaryTests
{
    public static IEnumerable<object[]> RequestEndpoints()
    {
        foreach (var type in new[] { typeof(AuthService), typeof(GameSystemService), typeof(BansService), typeof(UsersService) })
            foreach (var method in type.GetMethods().Where(m => m.GetParameters().Any(p => p.ParameterType.Name.EndsWith("Request", StringComparison.Ordinal))))
                yield return [type, method.Name];
    }

    [Theory]
    [MemberData(nameof(RequestEndpoints))]
    public async Task ServiceEndpoint_OnNullRequest_ReturnsSafeValidationBeforeDependencies(Type serviceType, string methodName)
    {
        object service = serviceType.Name switch
        {
            nameof(AuthService) => new AuthService(null!, null!, null!, Options.Create(new JwtSettings()), null!, null!),
            nameof(GameSystemService) => new GameSystemService(null!, NullLogger<GameSystemService>.Instance),
            nameof(BansService) => new BansService(null!, null!, NullLogger<BansService>.Instance, null!),
            _ => new UsersService(null!, null!, null!, NullLogger<UsersService>.Instance)
        };
        var method = serviceType.GetMethod(methodName)!;
        var parameters = method.GetParameters().Select(p => p.ParameterType.IsValueType
            ? Activator.CreateInstance(p.ParameterType) : null).ToArray();

        await Assert.ThrowsAsync<BusinessValidationException>(() => (Task)method.Invoke(service, parameters)!);
    }
}
