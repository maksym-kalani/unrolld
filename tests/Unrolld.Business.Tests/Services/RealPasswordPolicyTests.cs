using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Business.Configuration;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class RealPasswordPolicyTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _manager;
    private readonly SignInManager<AppUser> _signIn;
    private readonly IAuthContext _actor = Substitute.For<IAuthContext>();
    private readonly WriteCounter _writes = new();
    private readonly AuthService _service;

    public RealPasswordPolicyTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddData(new ConfigurationBuilder().Build());
        services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
        services.RemoveAll<DbContextOptions<AppDbContext>>();
        services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).AddInterceptors(_writes));
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _manager = _scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        _signIn = Substitute.For<SignInManager<AppUser>>(_manager, Substitute.For<IHttpContextAccessor>(),
            Substitute.For<IUserClaimsPrincipalFactory<AppUser>>(), null, null, null, null);
        _service = new AuthService(_manager, _signIn, _context, Options.Create(new JwtSettings
        {
            Key = "test-key-with-at-least-32-characters-for-validation",
            Issuer = "Test",
            Audience = "Test",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 7
        }), Substitute.For<INotificationService>(), _actor);
    }

    public static IEnumerable<object[]> InvalidNewPasswords()
    {
        foreach (var method in new[] { "Register", "Reset", "Change" })
            foreach (var password in new[] { "lower12!", "UPPER12!", "NoDigit!", "NoSymbol1", "Aa1!xxx", "Aa1!" + new string('x', 125) })
                yield return [method, password];
    }

    [Theory]
    [MemberData(nameof(InvalidNewPasswords))]
    public async Task SetPasswordAsync_OnInvalidPassword_RejectsWithoutWrites(string method, string password)
    {
        var user = await SeedUserAsync();
        var hash = user.PasswordHash;
        var stamp = user.SecurityStamp;
        var writes = _writes.Count;

        var error = await Record.ExceptionAsync(() => SetPasswordAsync(method, user, password));

        if (password.Length is < 8 or > 128)
            Assert.IsType<BusinessValidationException>(error);
        else
            Assert.IsType<PasswordValidationException>(error);
        Assert.Equal(writes, _writes.Count);
        Assert.Equal(hash, user.PasswordHash);
        Assert.Equal(stamp, user.SecurityStamp);
        Assert.Single(_context.Users);
        Assert.Empty(_context.RefreshTokens);
    }

    [Theory]
    [InlineData("Register", 8)]
    [InlineData("Register", 128)]
    [InlineData("Reset", 8)]
    [InlineData("Reset", 128)]
    [InlineData("Change", 8)]
    [InlineData("Change", 128)]
    public async Task SetPasswordAsync_OnBoundaryPassword_PreservesSpacesWithoutTruncation(string method, int length)
    {
        var user = await SeedUserAsync();
        var password = " Aa1!" + new string('x', length - 6) + " ";

        await SetPasswordAsync(method, user, password);

        var changed = method == "Register" ? await _manager.FindByNameAsync("new-user") : user;
        Assert.NotNull(changed);
        Assert.True(await _manager.CheckPasswordAsync(changed, password));
        Assert.False(await _manager.CheckPasswordAsync(changed, password.Trim()));
        Assert.False(await _manager.CheckPasswordAsync(changed, password[..^1]));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(128)]
    public async Task LoginAsync_OnBoundaryPassword_ForwardsExactInputWithoutCompositionOrTruncation(int length)
    {
        var password = " " + new string('x', length - 2) + " ";
        _signIn.PasswordSignInAsync("CaseSensitive", password, false, true).Returns(SignInResult.Failed);

        await Assert.ThrowsAsync<AuthenticationException>(() =>
            _service.LoginAsync(new LoginRequest { UserName = "CaseSensitive", Password = password }));
        await _signIn.Received(1).PasswordSignInAsync("CaseSensitive", password, false, true);
        Assert.Equal(0, _writes.Count);
    }

    [Fact]
    public async Task RegisterAsync_OnMaximumIdentityFields_PersistsExactValuesAndNormalizedFields()
    {
        await SeedUserAsync();
        var request = new RegisterRequest
        {
            UserName = "MixedCase".PadRight(256, 'x'),
            Email = "MixedCase".PadRight(250, 'e') + "@e.com",
            Password = "Valid123!"
        };

        await _service.RegisterAsync(request);

        var user = await _manager.FindByNameAsync(request.UserName);
        Assert.NotNull(user);
        Assert.Equal(request.UserName, user.UserName);
        Assert.Equal(request.Email, user.Email);
        Assert.Equal(256, user.NormalizedUserName!.Length);
        Assert.Equal(256, user.NormalizedEmail!.Length);
        Assert.Equal(_manager.NormalizeName(request.UserName), user.NormalizedUserName);
        Assert.Equal(_manager.NormalizeEmail(request.Email), user.NormalizedEmail);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(128)]
    public async Task ChangePasswordAsync_OnBoundaryCurrentPassword_VerifiesExactUntrimmedValue(int length)
    {
        var user = await SeedUserAsync();
        var password = " Aa1!" + new string('x', length - 6) + " ";
        Assert.True((await _manager.ChangePasswordAsync(user, "Current1!", password)).Succeeded);
        _signIn.CheckPasswordSignInAsync(user, password, true).Returns(SignInResult.Success);

        await _service.ChangePasswordAsync(new ChangePasswordRequest
        {
            CurrentPassword = password,
            NewPassword = "NewPass1!"
        });

        await _signIn.Received(1).CheckPasswordSignInAsync(user, password, true);
        Assert.True(await _manager.CheckPasswordAsync(user, "NewPass1!"));
    }

    private async Task<AppUser> SeedUserAsync()
    {
        var roles = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        Assert.True((await roles.CreateAsync(new IdentityRole(AppRoles.User))).Succeeded);
        var user = new AppUser { UserName = "existing", Email = "existing@example.com" };
        Assert.True((await _manager.CreateAsync(user, "Current1!")).Succeeded);
        _actor.UserId.Returns(user.Id);
        _signIn.CheckPasswordSignInAsync(user, "Current1!", true).Returns(SignInResult.Success);
        return user;
    }

    private async Task SetPasswordAsync(string method, AppUser user, string password)
    {
        switch (method)
        {
            case "Register":
                await _service.RegisterAsync(new RegisterRequest
                {
                    UserName = "new-user",
                    Email = "new@example.com",
                    Password = password
                });
                break;
            case "Reset":
                var token = await _manager.GeneratePasswordResetTokenAsync(user);
                await _service.ResetPasswordAsync(new ResetPasswordRequest
                {
                    Email = user.Email!,
                    Token = token,
                    NewPassword = password
                });
                break;
            default:
                await _service.ChangePasswordAsync(new ChangePasswordRequest
                {
                    CurrentPassword = "Current1!",
                    NewPassword = password
                });
                break;
        }
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private sealed class WriteCounter : SaveChangesInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }
}
