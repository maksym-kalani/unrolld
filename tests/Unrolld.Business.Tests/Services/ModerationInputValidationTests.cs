using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Logging.Abstractions;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests.Services;

public class ModerationInputValidationTests
{
    public static IEnumerable<object?[]> InvalidRequests()
    {
        foreach (var type in new[] { typeof(BanUserRequest), typeof(UnbanUserRequest) })
        {
            foreach (var property in type.GetProperties().Where(p => p.PropertyType == typeof(string)))
            {
                var request = ValidRequest(type);
                property.SetValue(request, "canary\0");
                yield return [request];
                if (property.Name != "UserId")
                {
                    request = ValidRequest(type);
                    property.SetValue(request, new string('r', 501));
                    yield return [request];
                }
                if (property.Name == "UnbanReason")
                    continue;
                foreach (var value in new string?[] { null, "", "  " })
                {
                    request = ValidRequest(type);
                    property.SetValue(request, value);
                    yield return [request];
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task ModerateAsync_OnInvalidText_RejectsBeforeIdentityOrStorage(object request)
    {
        var service = new BansService(null!, null!, NullLogger<BansService>.Instance, null!);
        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => request is BanUserRequest ban
            ? service.BanUserAsync(ban) : service.UnbanUserAsync((UnbanUserRequest)request));
        Assert.DoesNotContain("canary", error.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("target\0")]
    public async Task DeleteAsync_OnInvalidId_RejectsBeforeIdentityOrStorage(string? id)
    {
        var service = new UsersService(null!, null!, null!, NullLogger<UsersService>.Instance);
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.DeleteAsync(id!));
    }

    [Fact]
    public void Validate_OnReasonBoundsAndUnboundedTextIds_PreservesOptionalAndStorageSemantics()
    {
        var ban = new BanUserRequest { UserId = new string('x', 1000), Reason = " " + new string('R', 498) + " " };
        var unban = new UnbanUserRequest { UserId = "non-guid-id", UnbanReason = new string('r', 500) };
        Assert.True(Validator.TryValidateObject(ban, new ValidationContext(ban), [], true));
        Assert.True(Validator.TryValidateObject(unban, new ValidationContext(unban), [], true));
        unban.UnbanReason = null;
        Assert.True(Validator.TryValidateObject(unban, new ValidationContext(unban), [], true));
        unban.UnbanReason = "   ";
        Assert.True(Validator.TryValidateObject(unban, new ValidationContext(unban), [], true));
        Assert.Null(ban.BannedUntil);
    }

    private static object ValidRequest(Type type) => type == typeof(BanUserRequest)
        ? new BanUserRequest { UserId = "target", Reason = "reason" }
        : new UnbanUserRequest { UserId = "target" };
}
