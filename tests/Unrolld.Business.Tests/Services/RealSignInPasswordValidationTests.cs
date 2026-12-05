using Microsoft.AspNetCore.DataProtection;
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
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;
using Xunit.Abstractions;

namespace Unrolld.Business.Tests.Services;

public sealed class RealSignInPasswordValidationTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _manager;
    private readonly IAuthContext _actor = Substitute.For<IAuthContext>();
    private readonly WriteCounter _writes = new();
    private readonly ConfiguredPasswordValidator _validator = new();
    private readonly AuthService _service;
    private readonly ITestOutputHelper _output;

    public RealSignInPasswordValidationTests(ITestOutputHelper output)
    {
        _output = output;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddData(new ConfigurationBuilder().Build());
        services.AddSingleton<IPasswordValidator<AppUser>>(_validator);
        services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
        services.RemoveAll<DbContextOptions<AppDbContext>>();
        services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).AddInterceptors(_writes));
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        _context = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _manager = _scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var signIn = _scope.ServiceProvider.GetRequiredService<SignInManager<AppUser>>();
        _service = new AuthService(_manager, signIn, _context, Options.Create(new JwtSettings()),
            Substitute.For<INotificationService>(), _actor);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnInvalidComposition_PreservesPersistedFailedCountWithoutWrites()
    {
        var user = await SeedUserAsync(2);
        var writes = _writes.Count;
        var hash = user.PasswordHash;
        var stamp = user.SecurityStamp;
        var concurrencyStamp = user.ConcurrencyStamp;
        Assert.False(user.TwoFactorEnabled);

        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => _service.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "Current1!", NewPassword = "lower12!" }));

        var persisted = await _context.Users.AsNoTracking().SingleAsync();
        _output.WriteLine($"SaveChanges calls: {writes} -> {_writes.Count}; persisted AccessFailedCount: 2 -> {persisted.AccessFailedCount}");
        Assert.Contains(_manager.ErrorDescriber.PasswordRequiresUpper().Description, error.Errors);
        Assert.Equal(2, persisted.AccessFailedCount);
        Assert.Equal(writes, _writes.Count);
        Assert.Equal(hash, persisted.PasswordHash);
        Assert.Equal(stamp, persisted.SecurityStamp);
        Assert.Equal(concurrencyStamp, persisted.ConcurrencyStamp);
        Assert.Null(persisted.LockoutEnd);
        Assert.Null((await _context.RefreshTokens.AsNoTracking().SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnConfiguredValidatorRejection_PreservesStateWithoutWrites()
    {
        var user = await SeedUserAsync(2);
        _validator.RejectedPassword = "Blocked1!";
        Assert.Contains(_validator, _manager.PasswordValidators);
        var rejected = await _manager.CreateAsync(
            new AppUser { UserName = "blocked", Email = "blocked@example.com" }, _validator.RejectedPassword);
        Assert.False(rejected.Succeeded);
        Assert.Equal(ConfiguredPasswordValidator.Error, Assert.Single(rejected.Errors).Description);
        var writes = _writes.Count;
        var hash = user.PasswordHash;
        var stamp = user.SecurityStamp;
        var concurrencyStamp = user.ConcurrencyStamp;

        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => _service.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "Current1!", NewPassword = _validator.RejectedPassword }));

        Assert.Equal(ConfiguredPasswordValidator.Error, Assert.Single(error.Errors));
        var persisted = await _context.Users.AsNoTracking().SingleAsync();
        Assert.Equal(2, persisted.AccessFailedCount);
        Assert.Equal(writes, _writes.Count);
        Assert.Equal(hash, persisted.PasswordHash);
        Assert.Equal(stamp, persisted.SecurityStamp);
        Assert.Equal(concurrencyStamp, persisted.ConcurrencyStamp);
        Assert.Null((await _context.RefreshTokens.AsNoTracking().SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnSuccess_ChangesPasswordResetsFailedCountAndRevokesRefreshToken()
    {
        var user = await SeedUserAsync(2);
        var hash = user.PasswordHash;
        var stamp = user.SecurityStamp;

        await _service.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "Current1!", NewPassword = "NewPass1!" });

        var persisted = await _context.Users.AsNoTracking().SingleAsync();
        Assert.Equal(0, persisted.AccessFailedCount);
        Assert.NotEqual(hash, persisted.PasswordHash);
        Assert.NotEqual(stamp, persisted.SecurityStamp);
        Assert.True(await _manager.CheckPasswordAsync(persisted, "NewPass1!"));
        Assert.False(await _manager.CheckPasswordAsync(persisted, "Current1!"));
        var token = await _context.RefreshTokens.AsNoTracking().SingleAsync();
        Assert.NotNull(token.RevokedAt);
        Assert.Equal(RevokeReason.SecurityRevocation, token.RevokeReason);
    }

    [Theory]
    [InlineData(2, 3, false)]
    [InlineData(4, 0, true)]
    public async Task ChangePasswordAsync_OnWrongCurrentPassword_PreservesIdentityFailureAndLockoutSemantics(
        int initialFailedCount, int expectedFailedCount, bool lockedOut)
    {
        var user = await SeedUserAsync(initialFailedCount);
        var writes = _writes.Count;
        var hash = user.PasswordHash;
        var stamp = user.SecurityStamp;

        var error = await Assert.ThrowsAsync<AuthenticationException>(() => _service.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "Wrong123!", NewPassword = "NewPass1!" }));

        Assert.Equal(lockedOut ? StringConstants.AccountLockedOut : StringConstants.IncorrectCurrentPassword, error.Message);
        var persisted = await _context.Users.AsNoTracking().SingleAsync();
        Assert.Equal(expectedFailedCount, persisted.AccessFailedCount);
        Assert.True(_writes.Count > writes);
        Assert.Equal(lockedOut, await _manager.IsLockedOutAsync(persisted));
        Assert.Equal(hash, persisted.PasswordHash);
        Assert.Equal(stamp, persisted.SecurityStamp);
        Assert.Null((await _context.RefreshTokens.AsNoTracking().SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnAlreadyLockedOutAccount_RejectsWithoutFurtherWrites()
    {
        var user = await SeedUserAsync(2);
        Assert.True((await _manager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(15))).Succeeded);
        var writes = _writes.Count;
        var hash = user.PasswordHash;
        var stamp = user.SecurityStamp;
        var lockoutEnd = user.LockoutEnd;

        var error = await Assert.ThrowsAsync<AuthenticationException>(() => _service.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "Current1!", NewPassword = "NewPass1!" }));

        Assert.Equal(StringConstants.AccountLockedOut, error.Message);
        var persisted = await _context.Users.AsNoTracking().SingleAsync();
        Assert.Equal(2, persisted.AccessFailedCount);
        Assert.Equal(writes, _writes.Count);
        Assert.Equal(hash, persisted.PasswordHash);
        Assert.Equal(stamp, persisted.SecurityStamp);
        Assert.Equal(lockoutEnd, persisted.LockoutEnd);
        Assert.Null((await _context.RefreshTokens.AsNoTracking().SingleAsync()).RevokedAt);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnInvalidCompositionAndWrongCurrentPassword_RejectsWithoutCountingFailure()
    {
        await SeedUserAsync(2);
        var writes = _writes.Count;

        await Assert.ThrowsAsync<PasswordValidationException>(() => _service.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "Wrong123!", NewPassword = "lower12!" }));

        Assert.Equal(2, (await _context.Users.AsNoTracking().SingleAsync()).AccessFailedCount);
        Assert.Equal(writes, _writes.Count);
        Assert.Null((await _context.RefreshTokens.AsNoTracking().SingleAsync()).RevokedAt);
    }

    private async Task<AppUser> SeedUserAsync(int failedCount)
    {
        var user = new AppUser { UserName = "existing", Email = "existing@example.com" };
        Assert.True((await _manager.CreateAsync(user, "Current1!")).Succeeded);
        for (var i = 0; i < failedCount; i++)
            Assert.True((await _manager.AccessFailedAsync(user)).Succeeded);
        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = new string('a', 64),
            UserId = user.Id,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(1)
        });
        await _context.SaveChangesAsync();
        _actor.UserId.Returns(user.Id);
        return user;
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private sealed class ConfiguredPasswordValidator : IPasswordValidator<AppUser>
    {
        public const string Error = "The configured password policy rejected this password.";
        public string? RejectedPassword { get; set; }

        public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password) =>
            Task.FromResult(password == RejectedPassword
                ? IdentityResult.Failed(new IdentityError { Code = "ConfiguredPolicy", Description = Error })
                : IdentityResult.Success);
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
