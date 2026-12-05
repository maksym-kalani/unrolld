using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using Unrolld.Business.Configuration;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests.Services;

public class AuthInputValidationTests
{
    public static IEnumerable<object[]> InvalidRequests()
    {
        foreach (var (method, type) in Endpoints())
        {
            foreach (var property in type.GetProperties().Where(p => p.PropertyType == typeof(string)))
            {
                var request = ValidRequest(type);
                property.SetValue(request, "secret-canary\0");
                yield return [method, request];
                if (property.Name == "UserId")
                    continue;
                foreach (var invalid in new string?[] { null, "", "   " })
                {
                    request = ValidRequest(type);
                    property.SetValue(request, invalid);
                    yield return [method, request];
                }
                if (property.Name.Contains("Password"))
                {
                    foreach (var length in new[] { 7, 129 })
                    {
                        request = ValidRequest(type);
                        property.SetValue(request, new string('p', length));
                        yield return [method, request];
                    }
                }
                if (property.Name is "UserName" or "Email" or "Role")
                {
                    request = ValidRequest(type);
                    property.SetValue(request, property.Name == "Email" ? new string('e', 251) + "@e.com" : new string('u', 257));
                    yield return [method, request];
                }
            }
        }
        foreach (var role in new[] { "admin", " Admin ", "Unknown" })
            yield return ["AssignRoleAsync", new AssignRoleRequest { UserName = "valid", Role = role }];
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task AuthEndpoint_OnInvalidRequest_RejectsBeforeIdentityOrStorage(string method, object request)
    {
        var service = new AuthService(null!, null!, null!, Options.Create(new JwtSettings()), null!, null!);

        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() =>
            (Task)typeof(AuthService).GetMethod(method)!.Invoke(service, [request])!);
        Assert.DoesNotContain("secret-canary", error.Message);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(128)]
    public void Validate_OnPasswordBounds_AcceptsEveryPasswordInput(int length)
    {
        foreach (var (_, type) in Endpoints())
        {
            var request = ValidRequest(type);
            foreach (var property in type.GetProperties().Where(p => p.Name.Contains("Password")))
                property.SetValue(request, "Aa1!" + new string('x', length - 4));
            Assert.True(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
        }
    }

    private static IEnumerable<(string, Type)> Endpoints()
    {
        yield return ("RegisterAsync", typeof(RegisterRequest));
        yield return ("LoginAsync", typeof(LoginRequest));
        yield return ("ForgotPasswordAsync", typeof(ForgotPasswordRequest));
        yield return ("ResetPasswordAsync", typeof(ResetPasswordRequest));
        yield return ("ChangePasswordAsync", typeof(ChangePasswordRequest));
        yield return ("AssignRoleAsync", typeof(AssignRoleRequest));
        yield return ("RefreshTokenAsync", typeof(RefreshTokenRequest));
        yield return ("RevokeRefreshTokenAsync", typeof(RefreshTokenRequest));
    }

    private static object ValidRequest(Type type)
    {
        var request = Activator.CreateInstance(type)!;
        foreach (var property in type.GetProperties().Where(p => p.PropertyType == typeof(string)))
            property.SetValue(request, property.Name switch
            {
                "UserName" => "valid",
                "Email" => "valid@example.com",
                "Role" => "Moderator",
                "UserId" => null,
                _ => "Valid123!"
            });
        return request;
    }
}
