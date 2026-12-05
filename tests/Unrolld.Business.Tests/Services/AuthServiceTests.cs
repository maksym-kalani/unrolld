using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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

namespace Unrolld.Business.Tests.Services;

public sealed class AuthServiceTests : IDisposable
{
    private readonly AppDbContext _context;
    private readonly UserManager<AppUser> _userManager;
    private readonly SignInManager<AppUser> _signInManager;
    private readonly INotificationService _notificationService;
    private readonly IAuthContext _authContext;
    private readonly AuthService _service;

    public AuthServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new AppDbContext(options);

        var userStore = Substitute.For<IUserStore<AppUser>>();
        _userManager = Substitute.For<UserManager<AppUser>>(
            userStore, null, null, null, null, null, null, null, null);

        var contextAccessor = Substitute.For<IHttpContextAccessor>();
        var claimsFactory = Substitute.For<IUserClaimsPrincipalFactory<AppUser>>();
        _signInManager = Substitute.For<SignInManager<AppUser>>(
            _userManager, contextAccessor, claimsFactory, null, null, null, null);

        var jwtSettings = Options.Create(new JwtSettings
        {
            Key = "test-key-that-is-at-least-32-bytes-long!!!!!",
            Issuer = "TestIssuer",
            Audience = "TestAudience",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 7
        });

        _notificationService = Substitute.For<INotificationService>();
        _authContext = Substitute.For<IAuthContext>();
        _service = new AuthService(_userManager, _signInManager, _context, jwtSettings, _notificationService, _authContext);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _context.Dispose();
        GC.SuppressFinalize(this);
    }

    private static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexStringLower(bytes);
    }

    private void SetCurrentUser(string? userId)
    {
        _authContext.UserId.Returns(userId);
    }

    [Fact]
    public async Task LoginAsync_OnLockedOutAccount_ThrowsWithLockoutMessage()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _signInManager.PasswordSignInAsync(
                Arg.Any<string>(), Arg.Any<string>(), false, true)
            .Returns(SignInResult.LockedOut);
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.CheckPasswordAsync(user, "Valid123!").Returns(true);

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.LoginAsync(new LoginRequest { UserName = "auser", Password = "Valid123!" }));

        // Assert
        Assert.Contains("locked out", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoginAsync_WhenPermanentlyBanned_ThrowsWithReason()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _context.Users.Add(user);
        _context.UserBans.Add(new UserBan
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            BannedAt = DateTime.UtcNow.AddMinutes(-5),
            Reason = "cheating",
        });
        await _context.SaveChangesAsync();
        _signInManager.PasswordSignInAsync("auser", "Valid123!", false, true).Returns(SignInResult.LockedOut);
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.CheckPasswordAsync(user, "Valid123!").Returns(true);

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.LoginAsync(new LoginRequest { UserName = "auser", Password = "Valid123!" }));

        // Assert
        Assert.Contains("permanently banned", ex.Message);
        Assert.Contains("cheating", ex.Message);
    }

    [Fact]
    public async Task LoginAsync_WhenTemporarilyBanned_ThrowsWithReasonAndBannedUntil()
    {
        // Arrange
        var bannedUntil = DateTime.UtcNow.AddHours(1);
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _context.Users.Add(user);
        _context.UserBans.Add(new UserBan
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            BannedAt = DateTime.UtcNow.AddMinutes(-5),
            BannedUntil = bannedUntil,
            Reason = "spam",
        });
        await _context.SaveChangesAsync();
        _signInManager.PasswordSignInAsync("auser", "Valid123!", false, true).Returns(SignInResult.LockedOut);
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.CheckPasswordAsync(user, "Valid123!").Returns(true);

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.LoginAsync(new LoginRequest { UserName = "auser", Password = "Valid123!" }));

        // Assert
        Assert.Contains("banned until", ex.Message);
        Assert.Contains("spam", ex.Message);
        Assert.Contains(bannedUntil.ToString("u"), ex.Message);
    }

    [Fact]
    public async Task LoginAsync_WhenLockedOutWithWrongPassword_ThrowsInvalidUsernameOrPassword()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _signInManager.PasswordSignInAsync("auser", "Wrong123!", false, true).Returns(SignInResult.LockedOut);
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.CheckPasswordAsync(user, "Wrong123!").Returns(false);

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.LoginAsync(new LoginRequest { UserName = "auser", Password = "Wrong123!" }));

        // Assert
        Assert.Equal(StringConstants.InvalidUsernameOrPassword, ex.Message);
    }

    [Fact]
    public async Task LoginAsync_WhenTempBanExpired_Succeeds_LeavesUserBanRowWithNullUnbannedAt()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _context.Users.Add(user);
        _context.UserBans.Add(new UserBan
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            BannedAt = DateTime.UtcNow.AddHours(-2),
            BannedUntil = DateTime.UtcNow.AddHours(-1),
            Reason = "expired",
        });
        await _context.SaveChangesAsync();
        _signInManager.PasswordSignInAsync("auser", "Valid123!", false, true).Returns(SignInResult.Success);
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.GetRolesAsync(user).Returns(new List<string> { AppRoles.User });

        // Act
        var response = await _service.LoginAsync(new LoginRequest { UserName = "auser", Password = "Valid123!" });

        // Assert
        Assert.NotEmpty(response.AccessToken);
        var ban = await _context.UserBans.SingleAsync();
        Assert.Null(ban.UnbannedAt);
    }

    [Fact]
    public async Task LoginAsync_OnInvalidCredentials_ThrowsUnauthorized()
    {
        // Arrange
        _signInManager.PasswordSignInAsync(
                Arg.Any<string>(), Arg.Any<string>(), false, true)
            .Returns(SignInResult.Failed);

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.LoginAsync(new LoginRequest { UserName = "auser", Password = "Wrong123!" }));

        // Assert
        Assert.Contains("Invalid username or password", ex.Message);
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_OnTokenOwnedByDifferentUser_ThrowsForbidden()
    {
        // Arrange
        var token = new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("valid-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        };
        _context.RefreshTokens.Add(token);
        await _context.SaveChangesAsync();

        _userManager.FindByIdAsync("user-2").Returns(new AppUser { Id = "user-2", Email = "b@b.com" });
        SetCurrentUser("user-2");
        var request = new RefreshTokenRequest { RefreshToken = "valid-token" };

        // Act
        var ex = await Assert.ThrowsAsync<AuthorizationException>(
            () => _service.RevokeRefreshTokenAsync(request));

        // Assert
        Assert.Contains("does not belong", ex.Message);
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_OnOwnToken_RevokesSuccessfully()
    {
        // Arrange
        var token = new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("my-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        };
        _context.RefreshTokens.Add(token);
        await _context.SaveChangesAsync();

        _userManager.FindByIdAsync("user-1").Returns(new AppUser { Id = "user-1", Email = "a@b.com" });
        SetCurrentUser("user-1");
        var request = new RefreshTokenRequest { RefreshToken = "my-token" };

        // Act
        await _service.RevokeRefreshTokenAsync(request);

        // Assert
        var revoked = await _context.RefreshTokens.FirstAsync(r => r.Token == HashToken("my-token"));
        Assert.NotNull(revoked.RevokedAt);
    }

    [Fact]
    public async Task RefreshTokenAsync_OnValidToken_RevokesOldAndCreatesNew()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "a@b.com", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _context.Users.Add(user);
        var oldToken = new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("old-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        };
        _context.RefreshTokens.Add(oldToken);
        await _context.SaveChangesAsync();

        _userManager.GetRolesAsync(Arg.Any<AppUser>()).Returns(new List<string> { "User" });

        // Act
        var response = await _service.RefreshTokenAsync(
            new RefreshTokenRequest { RefreshToken = "old-token" });

        // Assert
        Assert.NotEmpty(response.AccessToken);
        Assert.NotEqual("old-token", response.RefreshToken);

        var oldRevoked = await _context.RefreshTokens.FirstOrDefaultAsync(r => r.Token == HashToken("old-token"));
        Assert.NotNull(oldRevoked);
        Assert.NotNull(oldRevoked.RevokedAt);
        Assert.Equal(RevokeReason.Rotated, oldRevoked.RevokeReason);
        Assert.Equal(2, await _context.RefreshTokens.CountAsync());
    }

    [Fact]
    public async Task RefreshTokenAsync_OnRevokedToken_RevokesAllUserTokensAndThrows()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "a@b.com", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _context.Users.Add(user);

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("stolen-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow,
            RevokedAt = DateTime.UtcNow.AddMinutes(-5),
            RevokeReason = RevokeReason.Rotated
        });

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("active-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });

        await _context.SaveChangesAsync();

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = "stolen-token" }));

        // Assert
        Assert.Contains("reuse detected", ex.Message, StringComparison.OrdinalIgnoreCase);

        var activeToken = await _context.RefreshTokens.FirstAsync(r => r.Token == HashToken("active-token"));
        Assert.NotNull(activeToken.RevokedAt);
    }

    [Fact]
    public async Task RefreshTokenAsync_OnExpiredToken_ThrowsUnauthorized()
    {
        // Arrange
        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("expired-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(-1),
            CreatedAt = DateTime.UtcNow.AddDays(-8)
        });
        await _context.SaveChangesAsync();

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = "expired-token" }));
    }

    [Fact]
    public async Task RefreshTokenAsync_OnValidToken_CleansUpStaleTokens()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "a@b.com", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _context.Users.Add(user);

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("current-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("expired-stale"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(-1),
            CreatedAt = DateTime.UtcNow.AddDays(-8)
        });

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("revoked-stale"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow,
            RevokedAt = DateTime.UtcNow.AddMinutes(-10),
            RevokeReason = RevokeReason.UserRevoked
        });

        await _context.SaveChangesAsync();

        _userManager.GetRolesAsync(Arg.Any<AppUser>()).Returns(new List<string> { "User" });

        // Act
        await _service.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = "current-token" });

        // Assert — rotated token is preserved for reuse detection, stale tokens are cleaned up
        Assert.Equal(2, await _context.RefreshTokens.CountAsync());
        Assert.Null(await _context.RefreshTokens.FirstOrDefaultAsync(r => r.Token == HashToken("expired-stale")));
        Assert.Null(await _context.RefreshTokens.FirstOrDefaultAsync(r => r.Token == HashToken("revoked-stale")));
        Assert.NotNull(await _context.RefreshTokens.FirstOrDefaultAsync(r => r.Token == HashToken("current-token")));
    }

    [Fact]
    public async Task RefreshTokenAsync_OnNonexistentToken_ThrowsUnauthorized()
    {
        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = "no-such-token" }));
    }

    [Fact]
    public async Task RegisterAsync_OnSuccess_ReturnsTokensAndCreatesUserWithRequestedUserName()
    {
        // Arrange
        AppUser? createdUser = null;
        _userManager.CreateAsync(Arg.Do<AppUser>(u => createdUser = u), Arg.Any<string>())
            .Returns(IdentityResult.Success);
        _userManager.AddToRoleAsync(Arg.Any<AppUser>(), AppRoles.User)
            .Returns(IdentityResult.Success);
        _userManager.GetRolesAsync(Arg.Any<AppUser>())
            .Returns(new List<string> { "User" });

        // Act
        var response = await _service.RegisterAsync(
            new RegisterRequest { UserName = "newuser", Email = "new@test.com", Password = "Str0ng!Pass" });

        // Assert
        Assert.NotEmpty(response.AccessToken);
        Assert.NotEmpty(response.RefreshToken);
        Assert.True(response.ExpiresAt > DateTime.UtcNow);
        Assert.Single(_context.RefreshTokens);
        Assert.NotNull(createdUser);
        Assert.Equal("newuser", createdUser.UserName);
        Assert.Equal("new@test.com", createdUser.Email);
    }

    [Fact]
    public async Task RegisterAsync_OnFailure_ThrowsPasswordValidationException()
    {
        // Arrange
        var errors = new[] { new IdentityError { Code = "PasswordRequiresDigit", Description = "Password too weak" } };
        _userManager.CreateAsync(Arg.Any<AppUser>(), Arg.Any<string>())
            .Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<PasswordValidationException>(
            () => _service.RegisterAsync(new RegisterRequest { UserName = "newuser", Email = "a@b.com", Password = "weakweak" }));

        // Assert
        Assert.Contains("Password too weak", ex.Errors);
    }

    [Fact]
    public async Task RegisterAsync_OnDuplicateUserName_ThrowsUsernameAlreadyInUse()
    {
        // Arrange
        var errors = new[] { new IdentityError { Code = "DuplicateUserName", Description = "Username 'taken' is already taken." } };
        _userManager.CreateAsync(Arg.Any<AppUser>(), Arg.Any<string>())
            .Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<ConflictException>(
            () => _service.RegisterAsync(new RegisterRequest { UserName = "taken", Email = "new@test.com", Password = "Str0ng!Pass" }));

        // Assert
        Assert.Equal(StringConstants.UsernameAlreadyInUse, ex.Message);
    }

    [Fact]
    public async Task RegisterAsync_OnDuplicateEmail_ThrowsEmailAlreadyInUse()
    {
        // Arrange
        var errors = new[] { new IdentityError { Code = "DuplicateEmail", Description = "Email 'taken@x.com' is already taken." } };
        _userManager.CreateAsync(Arg.Any<AppUser>(), Arg.Any<string>())
            .Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<ConflictException>(
            () => _service.RegisterAsync(new RegisterRequest { UserName = "newuser", Email = "taken@x.com", Password = "Str0ng!Pass" }));

        // Assert
        Assert.Equal(StringConstants.EmailAlreadyInUse, ex.Message);
    }

    [Fact]
    public async Task RegisterAsync_OnInvalidUserNameCharacters_ThrowsBusinessValidationException()
    {
        // Arrange
        var errors = new[] { new IdentityError { Code = "InvalidUserName", Description = "Username 'bad username!' is invalid, can only contain letters or digits." } };
        _userManager.CreateAsync(Arg.Any<AppUser>(), Arg.Any<string>())
            .Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.RegisterAsync(new RegisterRequest { UserName = "bad username!", Email = "new@test.com", Password = "Str0ng!Pass" }));

        // Assert
        Assert.Contains("invalid", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoginAsync_OnSuccess_ReturnsTokensWithCorrectClaims()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com", CreatedAt = DateTime.UtcNow };
        _signInManager.PasswordSignInAsync(
                Arg.Any<string>(), Arg.Any<string>(), false, true)
            .Returns(SignInResult.Success);
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.GetRolesAsync(user).Returns(new List<string> { "User", "Admin" });

        // Act
        var response = await _service.LoginAsync(
            new LoginRequest { UserName = "auser", Password = "weakweak" });

        // Assert
        Assert.NotEmpty(response.AccessToken);
        Assert.NotEmpty(response.RefreshToken);

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(response.AccessToken);
        Assert.Equal("user-1", jwt.Subject);
        Assert.Equal("a@b.com", jwt.Claims.First(c => c.Type == JwtRegisteredClaimNames.Email).Value);
        Assert.Equal("auser", jwt.Claims.First(c => c.Type == StringConstants.UserNameClaim).Value);
        Assert.Equal("TestIssuer", jwt.Issuer);
        Assert.Contains(jwt.Claims, c => c.Value == "Admin");
    }

    [Fact]
    public async Task LoginAsync_OnUserNotFoundAfterSignIn_ThrowsUnauthorized()
    {
        // Arrange
        _signInManager.PasswordSignInAsync(
                Arg.Any<string>(), Arg.Any<string>(), false, true)
            .Returns(SignInResult.Success);
        _userManager.FindByNameAsync(Arg.Any<string>()).Returns((AppUser?)null);

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.LoginAsync(new LoginRequest { UserName = "gone", Password = "Valid123!" }));
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_OnNonexistentToken_ThrowsUnauthorized()
    {
        // Arrange
        SetCurrentUser("user-2");
        var request = new RefreshTokenRequest { RefreshToken = "nope" };

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.RevokeRefreshTokenAsync(request));
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_OnAlreadyRevokedToken_ThrowsUnauthorized()
    {
        // Arrange
        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("revoked-token"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow,
            RevokedAt = DateTime.UtcNow.AddMinutes(-1)
        });
        await _context.SaveChangesAsync();

        SetCurrentUser("user-2");
        var request = new RefreshTokenRequest { RefreshToken = "revoked-token" };

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.RevokeRefreshTokenAsync(request));
    }

    [Fact]
    public async Task AssignRoleAsync_OnSuccess_AddsRole()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com" };
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.IsInRoleAsync(user, AppRoles.Moderator).Returns(false);
        _userManager.AddToRoleAsync(user, AppRoles.Moderator).Returns(IdentityResult.Success);

        // Act
        await _service.AssignRoleAsync(new AssignRoleRequest { UserName = "auser", Role = AppRoles.Moderator });

        // Assert
        await _userManager.Received(1).AddToRoleAsync(user, AppRoles.Moderator);
    }

    [Fact]
    public async Task AssignRoleAsync_OnUserNotFound_ThrowsNotFoundException()
    {
        // Arrange
        _userManager.FindByNameAsync(Arg.Any<string>()).Returns((AppUser?)null);

        // Act
        var ex = await Assert.ThrowsAsync<NotFoundException>(
            () => _service.AssignRoleAsync(new AssignRoleRequest { UserName = "nobody", Role = AppRoles.User }));

        // Assert
        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public async Task AssignRoleAsync_OnInvalidRole_ThrowsValidationException()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com" };
        _userManager.FindByNameAsync("auser").Returns(user);

        // Act
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.AssignRoleAsync(new AssignRoleRequest { UserName = "auser", Role = "SuperAdmin" }));

        // Assert
        Assert.Contains("Invalid role", ex.Message);
    }

    [Fact]
    public async Task AssignRoleAsync_OnDuplicateRole_ThrowsConflictException()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com" };
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.IsInRoleAsync(user, AppRoles.User).Returns(true);

        // Act
        var ex = await Assert.ThrowsAsync<ConflictException>(
            () => _service.AssignRoleAsync(new AssignRoleRequest { UserName = "auser", Role = AppRoles.User }));

        // Assert
        Assert.Contains("already has role", ex.Message);
    }

    [Fact]
    public async Task AssignRoleAsync_OnAddToRoleFailure_ThrowsValidationException()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", UserName = "auser", Email = "a@b.com" };
        _userManager.FindByNameAsync("auser").Returns(user);
        _userManager.IsInRoleAsync(user, AppRoles.Admin).Returns(false);
        var errors = new[] { new IdentityError { Description = "Role store error" } };
        _userManager.AddToRoleAsync(user, AppRoles.Admin).Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.AssignRoleAsync(new AssignRoleRequest { UserName = "auser", Role = AppRoles.Admin }));

        // Assert
        Assert.Contains("Role store error", ex.Message);
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnExistingUser_SendsNotification()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByEmailAsync("a@b.com").Returns(user);
        _userManager.GeneratePasswordResetTokenAsync(user).Returns("reset-token-123");

        // Act
        await _service.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "a@b.com" });

        // Assert
        await _notificationService.Received(1).SendPasswordResetTokenAsync("a@b.com", "reset-token-123");
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnNonexistentUser_DoesNotSendNotification()
    {
        // Arrange
        _userManager.FindByEmailAsync(Arg.Any<string>()).Returns((AppUser?)null);

        // Act
        await _service.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "nobody@test.com" });

        // Assert
        await _notificationService.DidNotReceive().SendPasswordResetTokenAsync(
            Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ResetPasswordAsync_OnValidToken_Succeeds()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByEmailAsync("a@b.com").Returns(user);
        _userManager.ResetPasswordAsync(user, "valid-token", "NewStr0ng!Pass")
            .Returns(IdentityResult.Success);

        // Act & Assert (no exception)
        await _service.ResetPasswordAsync(new ResetPasswordRequest
        {
            Email = "a@b.com",
            Token = "valid-token",
            NewPassword = "NewStr0ng!Pass"
        });

        await _userManager.Received(1).ResetPasswordAsync(user, "valid-token", "NewStr0ng!Pass");
    }

    [Fact]
    public async Task ResetPasswordAsync_OnInvalidToken_ThrowsBusinessValidationException()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByEmailAsync("a@b.com").Returns(user);
        var errors = new[] { new IdentityError { Code = "InvalidToken", Description = "Invalid token." } };
        _userManager.ResetPasswordAsync(user, Arg.Any<string>(), Arg.Any<string>())
            .Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.ResetPasswordAsync(new ResetPasswordRequest
            {
                Email = "a@b.com",
                Token = "bad-token",
                NewPassword = "NewStr0ng!Pass"
            }));

        // Assert
        Assert.Equal(StringConstants.PasswordResetFailed, ex.Message);
    }

    [Fact]
    public async Task ResetPasswordAsync_OnNonexistentUser_ThrowsBusinessValidationException()
    {
        // Arrange
        _userManager.FindByEmailAsync(Arg.Any<string>()).Returns((AppUser?)null);

        // Act
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.ResetPasswordAsync(new ResetPasswordRequest
            {
                Email = "nobody@test.com",
                Token = "token",
                NewPassword = "NewStr0ng!Pass"
            }));

        // Assert
        Assert.Equal(StringConstants.PasswordResetFailed, ex.Message);
    }

    [Fact]
    public async Task ResetPasswordAsync_OnWeakPassword_ThrowsPasswordValidationException()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByEmailAsync("a@b.com").Returns(user);
        var errors = new[] { new IdentityError { Code = "PasswordRequiresDigit", Description = "Passwords must have at least one digit." } };
        _userManager.ResetPasswordAsync(user, Arg.Any<string>(), Arg.Any<string>())
            .Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<PasswordValidationException>(
            () => _service.ResetPasswordAsync(new ResetPasswordRequest
            {
                Email = "a@b.com",
                Token = "valid-token",
                NewPassword = "weakweak"
            }));

        // Assert
        Assert.Contains("Passwords must have at least one digit.", ex.Errors);
    }

    [Fact]
    public async Task ResetPasswordAsync_OnSuccess_RevokesAllActiveRefreshTokens()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByEmailAsync("a@b.com").Returns(user);
        _userManager.ResetPasswordAsync(user, Arg.Any<string>(), Arg.Any<string>())
            .Returns(IdentityResult.Success);

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("active-1"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });
        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("active-2"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });
        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("other-user"),
            UserId = "user-2",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        await _service.ResetPasswordAsync(new ResetPasswordRequest
        {
            Email = "a@b.com",
            Token = "valid-token",
            NewPassword = "NewStr0ng!Pass"
        });

        // Assert
        var userTokens = await _context.RefreshTokens
            .Where(r => r.UserId == "user-1").ToListAsync();
        Assert.All(userTokens, t =>
        {
            Assert.NotNull(t.RevokedAt);
            Assert.Equal(RevokeReason.SecurityRevocation, t.RevokeReason);
        });

        var otherUserToken = await _context.RefreshTokens.FirstAsync(r => r.UserId == "user-2");
        Assert.Null(otherUserToken.RevokedAt);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnSuccess_ChangesPasswordAndRevokesAllRefreshTokens()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByIdAsync("user-1").Returns(user);
        SetCurrentUser("user-1");
        _signInManager.CheckPasswordSignInAsync(user, "Old!Pass1", true)
            .Returns(SignInResult.Success);
        _userManager.ChangePasswordAsync(user, "Old!Pass1", "New!Pass1")
            .Returns(IdentityResult.Success);

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("active-1"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });
        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("active-2"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        await _service.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = "Old!Pass1", NewPassword = "New!Pass1" });

        // Assert
        await _userManager.Received(1).ChangePasswordAsync(user, "Old!Pass1", "New!Pass1");
        var tokens = await _context.RefreshTokens.ToListAsync();
        Assert.All(tokens, t =>
        {
            Assert.NotNull(t.RevokedAt);
            Assert.Equal(RevokeReason.SecurityRevocation, t.RevokeReason);
        });
    }

    [Fact]
    public async Task ChangePasswordAsync_OnWrongCurrentPassword_ThrowsAuthenticationException()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByIdAsync("user-1").Returns(user);
        SetCurrentUser("user-1");
        _signInManager.CheckPasswordSignInAsync(user, "Wrong123!", true)
            .Returns(SignInResult.Failed);

        _context.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = HashToken("active-1"),
            UserId = "user-1",
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            CreatedAt = DateTime.UtcNow
        });
        await _context.SaveChangesAsync();

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.ChangePasswordAsync(
                new ChangePasswordRequest { CurrentPassword = "Wrong123!", NewPassword = "New!Pass1" }));

        // Assert
        Assert.Equal(StringConstants.IncorrectCurrentPassword, ex.Message);
        await _userManager.DidNotReceive().ChangePasswordAsync(
            Arg.Any<AppUser>(), Arg.Any<string>(), Arg.Any<string>());
        var token = await _context.RefreshTokens.FirstAsync();
        Assert.Null(token.RevokedAt);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnLockedOutAccount_ThrowsWithLockoutMessage()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByIdAsync("user-1").Returns(user);
        SetCurrentUser("user-1");
        _signInManager.CheckPasswordSignInAsync(user, Arg.Any<string>(), true)
            .Returns(SignInResult.LockedOut);

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.ChangePasswordAsync(
                new ChangePasswordRequest { CurrentPassword = "Current1!", NewPassword = "New!Pass1" }));

        // Assert
        Assert.Equal(StringConstants.AccountLockedOut, ex.Message);
        await _userManager.DidNotReceive().ChangePasswordAsync(
            Arg.Any<AppUser>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task ChangePasswordAsync_OnWeakNewPassword_ThrowsPasswordValidationException()
    {
        // Arrange
        var user = new AppUser { Id = "user-1", Email = "a@b.com" };
        _userManager.FindByIdAsync("user-1").Returns(user);
        SetCurrentUser("user-1");
        _signInManager.CheckPasswordSignInAsync(user, "Old!Pass1", true)
            .Returns(SignInResult.Success);
        var errors = new[]
        {
            new IdentityError { Code = "PasswordRequiresDigit", Description = "Passwords must have at least one digit." }
        };
        _userManager.ChangePasswordAsync(user, Arg.Any<string>(), Arg.Any<string>())
            .Returns(IdentityResult.Failed(errors));

        // Act
        var ex = await Assert.ThrowsAsync<PasswordValidationException>(
            () => _service.ChangePasswordAsync(
                new ChangePasswordRequest { CurrentPassword = "Old!Pass1", NewPassword = "weakweak" }));

        // Assert
        Assert.Contains("Passwords must have at least one digit.", ex.Errors);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnUserNotFound_ThrowsAuthenticationException()
    {
        // Arrange
        _userManager.FindByIdAsync(Arg.Any<string>()).Returns((AppUser?)null);
        SetCurrentUser("ghost");

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.ChangePasswordAsync(
                new ChangePasswordRequest { CurrentPassword = "Current1!", NewPassword = "NewPass1!" }));
    }

    [Fact]
    public async Task ChangePasswordAsync_OnMissingUserId_ThrowsAuthenticationException()
    {
        // Arrange
        SetCurrentUser(null);

        // Act
        var ex = await Assert.ThrowsAsync<AuthenticationException>(
            () => _service.ChangePasswordAsync(
                new ChangePasswordRequest { CurrentPassword = "Current1!", NewPassword = "NewPass1!" }));

        // Assert
        Assert.Equal(StringConstants.UserIdNotFoundInToken, ex.Message);
    }
}
