using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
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

public sealed class AuthServiceTests
{
    private const string UserName = "member";
    private const string Email = "member@example.com";
    private const string Password = "Valid123!";
    private const string UserId = "user-1";

    private readonly UserManager<AppUser> userManager = Substitute.For<UserManager<AppUser>>(
        Substitute.For<IUserStore<AppUser>>(), null, null, null, null, null, null, null, null);
    private readonly INotificationService notifications = Substitute.For<INotificationService>();
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly IAccountWriteCoordinator coordinator = Substitute.For<IAccountWriteCoordinator>();
    private readonly SignInManager<AppUser> signInManager;
    private readonly AuthService sut;

    public AuthServiceTests()
    {
        signInManager = Substitute.For<SignInManager<AppUser>>(userManager, Substitute.For<IHttpContextAccessor>(),
            Substitute.For<IUserClaimsPrincipalFactory<AppUser>>(), null, null, null, null);
        var context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        coordinator.ExecuteAsync(Arg.Any<Func<Task>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<Task>>()());
        coordinator.ExecuteAsync(Arg.Any<Func<Task<AccountWriteOutcome<AuthResponse>>>>(), Arg.Any<CancellationToken>())
            .Returns(async call => (await call.Arg<Func<Task<AccountWriteOutcome<AuthResponse>>>>()()).GetValue());
        coordinator.ExecuteAsync(Arg.Any<Func<Task<AccountWriteOutcome<bool>>>>(), Arg.Any<CancellationToken>())
            .Returns(async call => (await call.Arg<Func<Task<AccountWriteOutcome<bool>>>>()()).GetValue());
        coordinator.ExecuteAsync(Arg.Any<Func<Task<AccountWriteOutcome<string?>>>>(), Arg.Any<CancellationToken>())
            .Returns(async call => (await call.Arg<Func<Task<AccountWriteOutcome<string?>>>>()()).GetValue());
        userManager.FindByNameAsync(UserName).Returns(new AppUser { Id = UserId });
        var actor = new AppUser { Id = "actor" };
        coordinator.GetActorAsync(Arg.Any<CancellationToken>()).Returns(async _ =>
            !string.IsNullOrEmpty(authContext.UserId)
                ? await userManager.FindByIdAsync(authContext.UserId)
                    ?? throw new AuthenticationException(StringConstants.UserIdNotFoundInToken)
                : actor);
        userManager.IsInRoleAsync(actor, AppRoles.Admin).Returns(true);
        coordinator.IsRecoveryEligibleAsync(Arg.Any<AppUser>(), Arg.Any<CancellationToken>()).Returns(true);
        sut = new AuthService(userManager, signInManager, context, Options.Create(new JwtSettings()),
            notifications, coordinator);
    }

    public static TheoryData<string?, string?, string?> InvalidRegistration => new()
    {
        { null, Email, Password },
        { new string('u', 257), Email, Password },
        { UserName, "canary\0@example.com", Password },
        { UserName, new string('e', 251) + "@e.com", Password },
        { UserName, Email, new string('p', 7) },
        { UserName, Email, new string('p', 129) }
    };

    [Theory]
    [MemberData(nameof(InvalidRegistration))]
    public async Task RegisterAsync_OnInvalidInput_RejectsBeforeIdentity(string? userName, string? email, string? password)
    {
        // Arrange
        var request = new RegisterRequest { UserName = userName!, Email = email!, Password = password! };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.RegisterAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task RegisterAsync_OnNormalizedEmailOverflow_RejectsBeforeCreatingAccount()
    {
        // Arrange
        userManager.NormalizeEmail(Email).Returns(new string('E', 257));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.RegisterAsync(request));

        // Assert
        await userManager.DidNotReceive().CreateAsync(Arg.Any<AppUser>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData("DuplicateUserName", true)]
    [InlineData("DuplicateEmail", false)]
    public async Task RegisterAsync_OnIdentityConflict_ReturnsMatchingError(string code, bool isUserName)
    {
        // Arrange
        userManager.CreateAsync(Arg.Any<AppUser>(), Password).Returns(Failure(code, "Already exists"));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.RegisterAsync(request));

        // Assert
        Assert.Equal(isUserName ? StringConstants.UsernameAlreadyInUse : StringConstants.EmailAlreadyInUse, error.Message);
    }

    [Fact]
    public async Task RegisterAsync_OnBothIdentityConflicts_PreservesUsernamePrecedence()
    {
        // Arrange
        userManager.CreateAsync(Arg.Any<AppUser>(), Password).Returns(IdentityResult.Failed(
            new IdentityError { Code = "DuplicateEmail", Description = "Duplicate email" },
            new IdentityError { Code = "DuplicateUserName", Description = "Duplicate name" }));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.RegisterAsync(request));

        // Assert
        Assert.Equal(StringConstants.UsernameAlreadyInUse, error.Message);
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<AppUser>(), Arg.Any<string>());
    }

    [Fact]
    public async Task RegisterAsync_OnIdentityPasswordRejection_ReturnsPolicyErrors()
    {
        // Arrange
        userManager.CreateAsync(Arg.Any<AppUser>(), Password).Returns(Failure("PasswordRequiresDigit", "Missing digit"));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.RegisterAsync(request));

        // Assert
        Assert.Equal("Missing digit", Assert.Single(error.Errors));
    }

    [Fact]
    public async Task RegisterAsync_OnOtherIdentityRejection_ReturnsValidationError()
    {
        // Arrange
        userManager.CreateAsync(Arg.Any<AppUser>(), Password).Returns(Failure("InvalidUserName", "Invalid name"));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.RegisterAsync(request));

        // Assert
        Assert.Equal("Invalid name", error.Message);
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData(UserName, "canary\0password")]
    public async Task LoginAsync_OnInvalidInput_RejectsBeforeSignIn(string userName, string password)
    {
        // Arrange
        var request = new LoginRequest { UserName = userName, Password = password };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.LoginAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
        Assert.Empty(signInManager.ReceivedCalls());
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task LoginAsync_OnInvalidNormalizedUserName_RejectsBeforeSignIn()
    {
        // Arrange
        userManager.NormalizeName(UserName).Returns("canary\0");
        var request = new LoginRequest { UserName = UserName, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.LoginAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
        Assert.Empty(signInManager.ReceivedCalls());
    }

    [Theory]
    [InlineData(8)]
    [InlineData(128)]
    public async Task LoginAsync_OnPasswordBoundary_PassesUnchangedPasswordToIdentity(int length)
    {
        // Arrange
        var password = " " + new string('x', length - 2) + " ";
        signInManager.PasswordSignInAsync(UserName, password, false, true).Returns(SignInResult.Failed);
        var request = new LoginRequest { UserName = UserName, Password = password };

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(request));

        // Assert
        Assert.Equal(StringConstants.InvalidUsernameOrPassword, error.Message);
        await signInManager.Received(1).PasswordSignInAsync(UserName, password, false, true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoginAsync_OnLockoutWithoutPasswordProof_HidesLockout(bool accountExists)
    {
        // Arrange
        var user = accountExists ? new AppUser { Id = UserId } : null;
        signInManager.PasswordSignInAsync(UserName, Password, false, true).Returns(SignInResult.LockedOut);
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.CheckPasswordAsync(Arg.Any<AppUser>(), Password).Returns(false);
        var request = new LoginRequest { UserName = UserName, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(request));

        // Assert
        Assert.Equal(StringConstants.InvalidUsernameOrPassword, error.Message);
    }

    [Fact]
    public async Task LoginAsync_OnUserMissingAfterSignIn_ReturnsAuthenticationError()
    {
        // Arrange
        signInManager.PasswordSignInAsync(UserName, Password, false, true).Returns(SignInResult.Success);
        userManager.FindByNameAsync(UserName).Returns((AppUser?)null);
        var request = new LoginRequest { UserName = UserName, Password = Password };

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(request));
    }

    [Fact]
    public async Task RefreshTokenAsync_OnInvalidTokenInput_RejectsBeforeStorage()
    {
        // Arrange
        var request = new RefreshTokenRequest { RefreshToken = "canary\0" };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.RefreshTokenAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_OnInvalidUserId_RejectsBeforeStorage()
    {
        // Arrange
        var request = new RefreshTokenRequest { RefreshToken = "valid-token", UserId = "canary\0" };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.RevokeRefreshTokenAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
    }

    [Fact]
    public async Task AssignRoleAsync_OnMissingMembership_AddsRole()
    {
        // Arrange
        var user = new AppUser { Id = UserId };
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.IsInRoleAsync(user, AppRoles.Moderator).Returns(false);
        userManager.AddToRoleAsync(user, AppRoles.Moderator).Returns(IdentityResult.Success);
        var request = new AssignRoleRequest { UserName = UserName, Role = AppRoles.Moderator };

        // Act
        await sut.AssignRoleAsync(request);

        // Assert
        await userManager.Received(1).AddToRoleAsync(user, AppRoles.Moderator);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData(" Admin ")]
    [InlineData("Unknown")]
    public async Task AssignRoleAsync_OnInvalidRole_RejectsBeforeIdentity(string role)
    {
        // Arrange
        var request = new AssignRoleRequest { UserName = UserName, Role = role };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.AssignRoleAsync(request));

        // Assert
        Assert.Contains("Invalid role", error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task AssignRoleAsync_OnInvalidNormalizedRole_RejectsBeforeLookup()
    {
        // Arrange
        userManager.NormalizeName(AppRoles.User).Returns("canary\0");
        var request = new AssignRoleRequest { UserName = UserName, Role = AppRoles.User };

        // Act
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.AssignRoleAsync(request));

        // Assert
        await userManager.DidNotReceive().FindByNameAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task AssignRoleAsync_OnMissingAccount_ReturnsNotFound()
    {
        // Arrange
        userManager.FindByNameAsync(UserName).Returns((AppUser?)null);
        var request = new AssignRoleRequest { UserName = UserName, Role = AppRoles.User };

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.AssignRoleAsync(request));
    }

    [Fact]
    public async Task AssignRoleAsync_OnExistingMembership_ReturnsConflict()
    {
        // Arrange
        var user = new AppUser { Id = UserId };
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.IsInRoleAsync(user, AppRoles.User).Returns(true);
        var request = new AssignRoleRequest { UserName = UserName, Role = AppRoles.User };

        // Act
        await Assert.ThrowsAsync<ConflictException>(() => sut.AssignRoleAsync(request));

        // Assert
        await userManager.DidNotReceive().AddToRoleAsync(user, AppRoles.User);
    }

    [Fact]
    public async Task AssignRoleAsync_OnIdentityWriteFailure_ReturnsValidationError()
    {
        // Arrange
        var user = new AppUser { Id = UserId };
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.AddToRoleAsync(user, AppRoles.Admin).Returns(Failure("InvalidRole", "Role store error"));
        var request = new AssignRoleRequest { UserName = UserName, Role = AppRoles.Admin };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.AssignRoleAsync(request));

        // Assert
        Assert.Equal("Role store error", error.Message);
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnExistingAccount_SendsNotification()
    {
        // Arrange
        var user = new AppUser { Id = UserId, Email = Email };
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.GeneratePasswordResetTokenAsync(user).Returns("reset-token");
        var request = new ForgotPasswordRequest { Email = Email };

        // Act
        await sut.ForgotPasswordAsync(request);

        // Assert
        await notifications.Received(1).SendPasswordResetTokenAsync(Email, "reset-token");
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnMissingAccount_DoesNotNotify()
    {
        // Arrange
        userManager.FindByEmailAsync(Email).Returns((AppUser?)null);
        var request = new ForgotPasswordRequest { Email = Email };

        // Act
        await sut.ForgotPasswordAsync(request);

        // Assert
        Assert.Empty(notifications.ReceivedCalls());
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnNormalizedEmailAtLimit_UsesOriginalInputForLookup()
    {
        // Arrange
        var request = new ForgotPasswordRequest { Email = Email };
        userManager.NormalizeEmail(Email).Returns(new string('E', 250) + "@E.COM");
        userManager.FindByEmailAsync(Email).Returns((AppUser?)null);

        // Act
        await sut.ForgotPasswordAsync(request);

        // Assert
        await userManager.Received(1).FindByEmailAsync(Email);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetPasswordAsync_OnMissingAccountOrInvalidToken_ReturnsSameFailure(bool accountExists)
    {
        // Arrange
        const string token = "invalid-token";
        var user = accountExists ? new AppUser { Id = UserId } : null;
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.ResetPasswordAsync(Arg.Any<AppUser>(), token, Password).Returns(Failure("InvalidToken", "Internal error"));
        var request = new ResetPasswordRequest { Email = Email, Token = token, NewPassword = Password };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.ResetPasswordAsync(request));

        // Assert
        Assert.Equal(StringConstants.PasswordResetFailed, error.Message);
    }

    [Fact]
    public async Task ResetPasswordAsync_OnIdentityPasswordRejection_ReturnsPolicyErrors()
    {
        // Arrange
        var user = new AppUser { Id = UserId };
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.ResetPasswordAsync(user, "token", Password).Returns(Failure("PasswordRequiresDigit", "Missing digit"));
        var request = new ResetPasswordRequest { Email = Email, Token = "token", NewPassword = Password };

        // Act
        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.ResetPasswordAsync(request));

        // Assert
        Assert.Equal("Missing digit", Assert.Single(error.Errors));
    }

    [Theory]
    [InlineData("")]
    [InlineData("canary\0")]
    public async Task ResetPasswordAsync_OnInvalidTokenInput_RejectsBeforeIdentity(string token)
    {
        // Arrange
        var request = new ResetPasswordRequest { Email = Email, Token = token, NewPassword = Password };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.ResetPasswordAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnInvalidEmail_RejectsBeforeIdentity()
    {
        // Arrange
        var request = new ForgotPasswordRequest { Email = "not-an-email" };

        // Act
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.ForgotPasswordAsync(request));

        // Assert
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task ChangePasswordAsync_OnInvalidNewPasswordLength_RejectsBeforeAuthentication()
    {
        // Arrange
        var request = new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "short" };

        // Act
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.ChangePasswordAsync(request));

        // Assert
        Assert.Empty(authContext.ReceivedCalls());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(UserId)]
    public async Task ChangePasswordAsync_OnMissingIdentity_ReturnsAuthenticationError(string? id)
    {
        // Arrange
        authContext.UserId.Returns(id);
        userManager.FindByIdAsync(UserId).Returns((AppUser?)null);
        coordinator.GetActorAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<AppUser>(
            new AuthenticationException(StringConstants.UserIdNotFoundInToken)));
        var request = new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "NewPass1!" };

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(() => sut.ChangePasswordAsync(request));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangePasswordAsync_OnFailedCurrentPassword_ReturnsMatchingError(bool lockedOut)
    {
        // Arrange
        var user = new AppUser { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId).Returns(user);
        signInManager.CheckPasswordSignInAsync(user, Password, true).Returns(lockedOut ? SignInResult.LockedOut : SignInResult.Failed);
        var request = new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "NewPass1!" };

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.ChangePasswordAsync(request));

        // Assert
        Assert.Equal(lockedOut ? StringConstants.AccountLockedOut : StringConstants.IncorrectCurrentPassword, error.Message);
        await userManager.DidNotReceive().ChangePasswordAsync(user, Password, request.NewPassword);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnPasswordValidatorFailure_DoesNotCheckCurrentPassword()
    {
        // Arrange
        var user = new AppUser { Id = UserId };
        var request = new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "NewPass1!" };
        var validator = Substitute.For<IPasswordValidator<AppUser>>();
        validator.ValidateAsync(userManager, user, request.NewPassword).Returns(Failure("PasswordBlocked", "Not allowed"));
        userManager.PasswordValidators.Add(validator);
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId).Returns(user);

        // Act
        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.ChangePasswordAsync(request));

        // Assert
        Assert.Equal("Not allowed", Assert.Single(error.Errors));
        Assert.Empty(signInManager.ReceivedCalls());
    }

    private static IdentityResult Failure(string code, string description) =>
        IdentityResult.Failed(new IdentityError { Code = code, Description = description });
}
