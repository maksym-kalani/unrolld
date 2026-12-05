using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Business.Configuration;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Services;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public class NormalizedIdentityValidationTests
{
    [Theory]
    [InlineData("RegisterAsync", "UserName")]
    [InlineData("RegisterAsync", "Email")]
    [InlineData("LoginAsync", "UserName")]
    [InlineData("AssignRoleAsync", "UserName")]
    [InlineData("ForgotPasswordAsync", "Email")]
    [InlineData("ResetPasswordAsync", "Email")]
    public async Task AuthEndpoint_OnNormalizedIdentityOverflow_RejectsBeforeStore(string method, string field)
    {
        var normalizer = new UpperInvariantLookupNormalizer();
        var value = field == "Email" ? "\u0344" + new string('x', 249) + "@e.com" : "\u0344" + new string('x', 255);
        Assert.Equal(256, value.Length);
        Assert.Equal(257, normalizer.NormalizeName(value).Length);
        var store = Substitute.For<IUserStore<AppUser>>();
        using var manager = CreateManager(store, normalizer);
        var service = new AuthService(manager, null!, null!, Options.Create(new JwtSettings()), null!, null!);
        var request = CreateRequest(method);
        request.GetType().GetProperty(field)!.SetValue(request, value);

        var error = await Assert.ThrowsAsync<BusinessValidationException>(() =>
            (Task)typeof(AuthService).GetMethod(method)!.Invoke(service, [request])!);
        Assert.DoesNotContain(value, error.Message);
        Assert.Empty(store.ReceivedCalls());
    }

    [Theory]
    [InlineData("RegisterAsync", "UserName")]
    [InlineData("RegisterAsync", "Email")]
    [InlineData("LoginAsync", "UserName")]
    [InlineData("AssignRoleAsync", "UserName")]
    [InlineData("ForgotPasswordAsync", "Email")]
    [InlineData("ResetPasswordAsync", "Email")]
    public async Task AuthEndpoint_OnConfiguredNormalizerOverflow_RejectsBeforeStore(string method, string field)
    {
        var normalizer = Substitute.For<ILookupNormalizer>();
        normalizer.NormalizeName(Arg.Any<string>()).Returns(call => field == "UserName" ? new string('n', 257) : call.Arg<string>());
        normalizer.NormalizeEmail(Arg.Any<string>()).Returns(call => field == "Email" ? new string('n', 257) : call.Arg<string>());
        var store = Substitute.For<IUserStore<AppUser>>();
        using var manager = CreateManager(store, normalizer);
        var service = new AuthService(manager, null!, null!, Options.Create(new JwtSettings()), null!, null!);

        await Assert.ThrowsAsync<BusinessValidationException>(() =>
            (Task)typeof(AuthService).GetMethod(method)!.Invoke(service, [CreateRequest(method)])!);
        Assert.Empty(store.ReceivedCalls());
    }

    [Theory]
    [InlineData("RegisterAsync", "UserName")]
    [InlineData("RegisterAsync", "Email")]
    [InlineData("LoginAsync", "UserName")]
    [InlineData("AssignRoleAsync", "UserName")]
    [InlineData("ForgotPasswordAsync", "Email")]
    [InlineData("ResetPasswordAsync", "Email")]
    public async Task AuthEndpoint_OnNormalizedNul_RejectsBeforeStore(string method, string field)
    {
        var normalizer = Substitute.For<ILookupNormalizer>();
        normalizer.NormalizeName(Arg.Any<string>()).Returns(call => field == "UserName" ? "normalized\0" : call.Arg<string>());
        normalizer.NormalizeEmail(Arg.Any<string>()).Returns(call => field == "Email" ? "normalized\0" : call.Arg<string>());
        var store = Substitute.For<IUserStore<AppUser>>();
        using var manager = CreateManager(store, normalizer);
        var service = new AuthService(manager, null!, null!, Options.Create(new JwtSettings()), null!, null!);

        await Assert.ThrowsAsync<BusinessValidationException>(() =>
            (Task)typeof(AuthService).GetMethod(method)!.Invoke(service, [CreateRequest(method)])!);
        Assert.Empty(store.ReceivedCalls());
    }

    [Theory]
    [InlineData("RegisterAsync", "UserName")]
    [InlineData("RegisterAsync", "Email")]
    [InlineData("LoginAsync", "UserName")]
    [InlineData("AssignRoleAsync", "UserName")]
    [InlineData("ForgotPasswordAsync", "Email")]
    [InlineData("ResetPasswordAsync", "Email")]
    public async Task AuthEndpoint_OnMalformedIdentityUnicode_ReturnsSafeValidation(string method, string field)
    {
        var store = Substitute.For<IUserStore<AppUser>>();
        using var manager = CreateManager(store, new UpperInvariantLookupNormalizer());
        var service = new AuthService(manager, null!, null!, Options.Create(new JwtSettings()), null!, null!);
        var request = CreateRequest(method);
        request.GetType().GetProperty(field)!.SetValue(request, field == "Email" ? "\ud800@e.com" : "\ud800");

        await Assert.ThrowsAsync<BusinessValidationException>(() =>
            (Task)typeof(AuthService).GetMethod(method)!.Invoke(service, [request])!);
        Assert.Empty(store.ReceivedCalls());
    }

    [Theory]
    [InlineData("overflow")]
    [InlineData("nul")]
    public async Task AssignRoleAsync_OnInvalidNormalizedRole_RejectsBeforeStore(string failure)
    {
        var normalizer = Substitute.For<ILookupNormalizer>();
        var normalizedRole = failure == "overflow" ? new string('r', 257) : "role\0";
        normalizer.NormalizeName(Arg.Any<string>()).Returns(call => call.Arg<string>() == "User"
            ? normalizedRole
            : call.Arg<string>());
        var store = Substitute.For<IUserStore<AppUser>>();
        using var manager = CreateManager(store, normalizer);
        var service = new AuthService(manager, null!, null!, Options.Create(new JwtSettings()), null!, null!);

        await Assert.ThrowsAsync<BusinessValidationException>(() =>
            service.AssignRoleAsync(new AssignRoleRequest { UserName = "valid", Role = "User" }));
        Assert.Empty(store.ReceivedCalls());
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnMaximumNormalizedEmail_UsesExactIdentityNormalization()
    {
        var value = "\u0344" + new string('x', 248) + "@e.com";
        var normalizer = new UpperInvariantLookupNormalizer();
        var normalized = normalizer.NormalizeEmail(value);
        Assert.Equal(255, value.Length);
        Assert.Equal(256, normalized.Length);
        var store = Substitute.For<IUserEmailStore<AppUser>>();
        using var manager = CreateManager(store, normalizer);
        var service = new AuthService(manager, null!, null!, Options.Create(new JwtSettings()), null!, null!);
        var request = new ForgotPasswordRequest { Email = value };

        await service.ForgotPasswordAsync(request);

        await store.Received(1).FindByEmailAsync(normalized, Arg.Any<CancellationToken>());
        Assert.Equal(value, request.Email);
    }

    private static UserManager<AppUser> CreateManager(IUserStore<AppUser> store, ILookupNormalizer normalizer) =>
        new(store, Options.Create(new IdentityOptions()), new PasswordHasher<AppUser>(), [], [], normalizer,
            new IdentityErrorDescriber(), null!, NullLogger<UserManager<AppUser>>.Instance);

    private static object CreateRequest(string method) => method switch
    {
        "RegisterAsync" => new RegisterRequest { UserName = "valid", Email = "valid@example.com", Password = "Valid123!" },
        "LoginAsync" => new LoginRequest { UserName = "valid", Password = "Valid123!" },
        "AssignRoleAsync" => new AssignRoleRequest { UserName = "valid", Role = "User" },
        "ForgotPasswordAsync" => new ForgotPasswordRequest { Email = "valid@example.com" },
        _ => new ResetPasswordRequest { Email = "valid@example.com", Token = "token", NewPassword = "Valid123!" }
    };
}
