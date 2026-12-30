using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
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
    private const long UserId = 21L;

    private readonly UserManager<User> userManager = Substitute.For<UserManager<User>>(
        Substitute.For<IUserStore<User>>(), null, null, null, null, null, null, null, null);
    private readonly IPasswordResetTokenSender passwordResetTokenSender = Substitute.For<IPasswordResetTokenSender>();
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly SignInManager<User> signInManager;
    private readonly AppDbContext context = MockDbContext.Create();
    private readonly TimeProvider timeProvider = Substitute.For<TimeProvider>();
    private readonly ILogger<AuthService> logger = Substitute.For<ILogger<AuthService>>();
    private readonly JwtSettings settings = new()
    {
        Key = new string('k', 64),
        Issuer = "unit-issuer",
        Audience = "unit-audience",
    };
    private readonly AuthService sut;

    public AuthServiceTests()
    {
        signInManager = Substitute.For<SignInManager<User>>(userManager, Substitute.For<IHttpContextAccessor>(),
            Substitute.For<IUserClaimsPrincipalFactory<User>>(), null, null, null, null);
        timeProvider.GetUtcNow().Returns(_ => DateTimeOffset.UtcNow);
        logger.IsEnabled(LogLevel.Warning).Returns(true);
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        MockDbContext.Transaction(context);
        sut = new AuthService(userManager, signInManager, context, Options.Create(settings), passwordResetTokenSender,
            authContext, Options.Create(new DataProtectionTokenProviderOptions()), timeProvider, logger);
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
        await userManager.DidNotReceive().CreateAsync(Arg.Any<User>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData("DuplicateUserName", true)]
    [InlineData("DuplicateEmail", false)]
    public async Task RegisterAsync_OnIdentityConflict_ReturnsMatchingError(string code, bool isUserName)
    {
        // Arrange
        PrepareRegistration();
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(Failure(code, "Already exists"));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.RegisterAsync(request));

        // Assert
        Assert.Equal(isUserName ? StringConstants.UsernameAlreadyInUse : StringConstants.EmailAlreadyInUse, error.Message);
    }

    [Fact]
    public async Task RegisterAsync_OnIdentityPasswordRejection_ReturnsPolicyErrors()
    {
        // Arrange
        PrepareRegistration();
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(Failure("PasswordRequiresDigit", "Missing digit"));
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
        PrepareRegistration();
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(Failure("InvalidUserName", "Invalid name"));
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
        var user = new User { Id = UserId };
        userManager.FindByNameAsync(UserName).Returns(user);
        signInManager.PasswordSignInAsync(user, password, false, true).Returns(SignInResult.Failed);
        var request = new LoginRequest { UserName = UserName, Password = password };

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(request));

        // Assert
        Assert.Equal(StringConstants.InvalidUsernameOrPassword, error.Message);
        await signInManager.Received(1).PasswordSignInAsync(user, password, false, true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoginAsync_OnLockoutWithoutPasswordProof_HidesLockout(bool accountExists)
    {
        // Arrange
        var user = accountExists ? new User { Id = UserId } : null;
        signInManager.PasswordSignInAsync(Arg.Any<User>(), Password, false, true).Returns(SignInResult.LockedOut);
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.CheckPasswordAsync(Arg.Any<User>(), Password).Returns(false);
        var request = new LoginRequest { UserName = UserName, Password = Password };

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(request));

        // Assert
        Assert.Equal(StringConstants.InvalidUsernameOrPassword, error.Message);
    }

    [Fact]
    public async Task LoginAsync_OnDeletedAccount_RejectsBeforeSignIn()
    {
        userManager.FindByNameAsync(UserName).Returns(new User { Id = UserId, DeletedAt = DateTime.UnixEpoch });
        var request = new LoginRequest { UserName = UserName, Password = Password };

        await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(request));

        Assert.Empty(signInManager.ReceivedCalls());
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
    public async Task LogoutAsync_OnMissingActor_RejectsBeforeAccountLookup()
    {
        await Assert.ThrowsAsync<AuthenticationException>(() => sut.LogoutAsync());

        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task AssignRoleAsync_OnMissingMembership_AddsRole()
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var user = new User { Id = UserId };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        userManager.IsInRoleAsync(user, AppRoles.Moderator).Returns(false);
        userManager.AddToRoleAsync(user, AppRoles.Moderator).Returns(IdentityResult.Success);
        var request = new AssignRoleRequest { UserId = UserId, Role = AppRoles.Moderator };

        // Act
        var created = await sut.AssignRoleAsync(request);

        // Assert
        Assert.True(created);
        await userManager.Received(1).AddToRoleAsync(user, AppRoles.Moderator);
        context.RoleAssignmentAudits.Received(1).Add(Arg.Is<RoleAssignmentAudit>(audit =>
            audit.ActorUserId == UserId + 1 && audit.TargetUserId == UserId && audit.Role == AppRoles.Moderator
            && audit.AssignedAt.Kind == DateTimeKind.Utc));
        await context.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("admin")]
    [InlineData(" Admin ")]
    [InlineData("Unknown")]
    public async Task AssignRoleAsync_OnInvalidRole_RejectsBeforeIdentity(string role)
    {
        // Arrange
        var request = new AssignRoleRequest { UserId = UserId, Role = role };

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
        var request = new AssignRoleRequest { UserId = UserId, Role = AppRoles.User };

        // Act
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.AssignRoleAsync(request));

        // Assert
        await userManager.DidNotReceive().FindByIdAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task AssignRoleAsync_OnMissingAccount_ReturnsNotFound()
    {
        // Arrange
        PrepareRoleAssignment();
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns((User?)null);
        var request = new AssignRoleRequest { UserId = UserId, Role = AppRoles.User };

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.AssignRoleAsync(request));
    }

    [Fact]
    public async Task AssignRoleAsync_OnDeletedAccount_RejectsBeforeWritingRole()
    {
        PrepareRoleAssignment();
        var user = new User { Id = UserId, DeletedAt = DateTime.UnixEpoch };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        var request = new AssignRoleRequest { UserId = UserId, Role = AppRoles.User };

        await Assert.ThrowsAsync<ConflictException>(() => sut.AssignRoleAsync(request));

        await userManager.DidNotReceive().AddToRoleAsync(user, AppRoles.User);
    }

    [Fact]
    public async Task AssignRoleAsync_OnExistingMembership_ReturnsFalseWithoutWriting()
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var user = new User { Id = UserId };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        userManager.IsInRoleAsync(user, AppRoles.User).Returns(true);
        var request = new AssignRoleRequest { UserId = UserId, Role = AppRoles.User };

        // Act
        var created = await sut.AssignRoleAsync(request);

        // Assert
        Assert.False(created);
        await userManager.DidNotReceive().AddToRoleAsync(user, AppRoles.User);
        Assert.Empty(context.RoleAssignmentAudits.ReceivedCalls());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignRoleAsync_OnIdentityWriteFailure_ReturnsValidationError()
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var user = new User { Id = UserId };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        userManager.AddToRoleAsync(user, AppRoles.Admin).Returns(IdentityResult.Failed(
            new IdentityError { Code = "InvalidRole", Description = "Role store error" },
            new IdentityError { Code = "DefaultError", Description = "private-store-details" }));
        var request = new AssignRoleRequest { UserId = UserId, Role = AppRoles.Admin };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.AssignRoleAsync(request));

        // Assert
        Assert.Equal(StringConstants.RoleAssignmentFailed, error.Message);
        var arguments = Assert.Single(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log)
            && Equals(call.GetArguments()[0], LogLevel.Warning)).GetArguments();
        Assert.Equal(LogLevel.Warning, arguments[0]);
        Assert.Null(arguments[3]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        Assert.Equal(new KeyValuePair<string, object?>[]
        {
            new("ErrorCodes", "InvalidRole, DefaultError"),
            new("{OriginalFormat}", "Role assignment failed with Identity error codes {ErrorCodes}")
        }, state);
        Assert.Empty(context.RoleAssignmentAudits.ReceivedCalls());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public async Task AssignRoleAsync_OnInvalidAccountId_RejectsBeforeIdentity(long userId)
    {
        // Arrange
        var request = new AssignRoleRequest { UserId = userId, Role = AppRoles.User };

        // Act
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.AssignRoleAsync(request));

        // Assert
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnEligibleAccount_SendsPasswordResetToken()
    {
        // Arrange
        var user = new User { Id = UserId, Email = Email, LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(5) };
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.GeneratePasswordResetTokenAsync(user).Returns("reset-token");
        var request = new ForgotPasswordRequest { Email = Email };

        // Act
        await sut.ForgotPasswordAsync(request);

        // Assert
        await passwordResetTokenSender.Received(1).SendPasswordResetTokenAsync(user, "reset-token", Arg.Any<DateTime>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ForgotPasswordAsync_OnDeletedOrBannedAccount_DoesNotGenerateToken(bool deleted)
    {
        // Arrange
        var user = new User { Id = UserId, Email = Email, DeletedAt = deleted ? DateTime.UtcNow : null };
        userManager.FindByEmailAsync(Email).Returns(user);
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        bans.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(true));

        // Act
        await sut.ForgotPasswordAsync(new ForgotPasswordRequest { Email = Email });

        // Assert
        await userManager.DidNotReceive().GeneratePasswordResetTokenAsync(user);
        Assert.Empty(passwordResetTokenSender.ReceivedCalls());
        if (deleted)
            context.DidNotReceive().Set<UserBan>();
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnMissingAccount_DoesNotSendPasswordResetToken()
    {
        // Arrange
        userManager.FindByEmailAsync(Email).Returns((User?)null);
        var request = new ForgotPasswordRequest { Email = Email };

        // Act
        await sut.ForgotPasswordAsync(request);

        // Assert
        Assert.Empty(passwordResetTokenSender.ReceivedCalls());
    }

    [Fact]
    public async Task ForgotPasswordAsync_OnNormalizedEmailAtLimit_UsesOriginalInputForLookup()
    {
        // Arrange
        var request = new ForgotPasswordRequest { Email = Email };
        userManager.NormalizeEmail(Email).Returns(new string('E', 250) + "@E.COM");
        userManager.FindByEmailAsync(Email).Returns((User?)null);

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
        var user = accountExists ? new User { Id = UserId } : null;
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.ResetPasswordAsync(Arg.Any<User>(), token, Password).Returns(Failure("InvalidToken", "Internal error"));
        var request = new ResetPasswordRequest { Email = Email, Token = token, NewPassword = Password };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.ResetPasswordAsync(request));

        // Assert
        Assert.Equal(StringConstants.PasswordResetFailed, error.Message);
    }

    [Fact]
    public async Task ResetPasswordAsync_OnDeletedAccount_ReturnsGenericFailureWithoutIdentityWrite()
    {
        var user = new User { Id = UserId, DeletedAt = DateTime.UnixEpoch };
        userManager.FindByEmailAsync(Email).Returns(user);
        var request = new ResetPasswordRequest { Email = Email, Token = "fixture", NewPassword = Password };

        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.ResetPasswordAsync(request));

        Assert.Equal(StringConstants.PasswordResetFailed, error.Message);
        await userManager.DidNotReceive().ResetPasswordAsync(user, request.Token, request.NewPassword);
    }

    [Fact]
    public async Task ResetPasswordAsync_OnIdentityPasswordRejection_ReturnsPolicyErrors()
    {
        // Arrange
        var user = new User { Id = UserId };
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.ResetPasswordAsync(user, "token", Password).Returns(Failure("PasswordRequiresDigit", "Missing digit"));
        var request = new ResetPasswordRequest { Email = Email, Token = "token", NewPassword = Password };

        // Act
        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.ResetPasswordAsync(request));

        // Assert
        Assert.Equal("Missing digit", Assert.Single(error.Errors));
    }

    [Fact]
    public async Task ResetPasswordAsync_OnPolicyRejection_ValidatesBeforeLookupOrTokenChecks()
    {
        var first = Substitute.For<IPasswordValidator<User>>();
        var second = Substitute.For<IPasswordValidator<User>>();
        first.ValidateAsync(userManager, Arg.Any<User>(), Password).Returns(Failure("PasswordFirst", "first"));
        second.ValidateAsync(userManager, Arg.Any<User>(), Password).Returns(Failure("PasswordSecond", "second"));
        userManager.PasswordValidators.Add(first);
        userManager.PasswordValidators.Add(second);

        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.ResetPasswordAsync(
            new ResetPasswordRequest { Email = Email, Token = "proof", NewPassword = Password }));

        Assert.Equal(["first", "second"], error.Errors);
        await userManager.DidNotReceive().FindByEmailAsync(Arg.Any<string>());
        await userManager.DidNotReceive().ResetPasswordAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetPasswordAsync_OnRequiredLockoutWriteRejection_DoesNotRevokeOrCommit(bool counterFails)
    {
        var user = new User { Id = UserId };
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.ResetPasswordAsync(user, "proof", Password).Returns(IdentityResult.Success);
        userManager.ResetAccessFailedCountAsync(user).Returns(counterFails ? Failure("ConcurrencyFailure", "private-details") : IdentityResult.Success);
        userManager.SetLockoutEndDateAsync(user, null).Returns(Failure("ConcurrencyFailure", "private-details"));
        var transaction = MockDbContext.Transaction(context);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.ResetPasswordAsync(
            new ResetPasswordRequest { Email = Email, Token = "proof", NewPassword = Password }));

        Assert.DoesNotContain("private-details", error.Message);
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await userManager.Received(counterFails ? 0 : 1).SetLockoutEndDateAsync(user, null);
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
    public async Task ChangePasswordAsync_OnMissingIdentity_ReturnsAuthenticationError(long? id)
    {
        // Arrange
        authContext.UserId.Returns(id);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns((User?)null);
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
        var user = new User { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        signInManager.CheckPasswordSignInAsync(user, Password, true).Returns(lockedOut ? SignInResult.LockedOut : SignInResult.Failed);
        var request = new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "NewPass1!" };
        var transaction = MockDbContext.Transaction(context);

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.ChangePasswordAsync(request));

        // Assert
        Assert.Equal(lockedOut ? StringConstants.AccountLockedOut : StringConstants.IncorrectCurrentPassword, error.Message);
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await userManager.DidNotReceive().ChangePasswordAsync(user, Password, request.NewPassword);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnPasswordValidatorFailure_DoesNotCheckCurrentPassword()
    {
        // Arrange
        var user = new User { Id = UserId };
        var request = new ChangePasswordRequest { CurrentPassword = Password, NewPassword = "NewPass1!" };
        var validator = Substitute.For<IPasswordValidator<User>>();
        validator.ValidateAsync(userManager, user, request.NewPassword).Returns(Failure("PasswordBlocked", "Not allowed"));
        userManager.PasswordValidators.Add(validator);
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);

        // Act
        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.ChangePasswordAsync(request));

        // Assert
        Assert.Equal("Not allowed", Assert.Single(error.Errors));
        Assert.Empty(signInManager.ReceivedCalls());
    }

    [Theory]
    [InlineData("none")]
    [InlineData("permanent")]
    [InlineData("temporary")]
    public async Task LoginAsync_OnLockedAccountWithCorrectProof_MapsSelectedBan(string restriction)
    {
        // Arrange
        var user = new User { Id = UserId };
        signInManager.PasswordSignInAsync(user, Password, false, true).Returns(SignInResult.LockedOut);
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.CheckPasswordAsync(user, Password).Returns(true);
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        UserBan? ban = new UserBan { UserId = UserId, Reason = "restriction-reason", BannedUntil = restriction == "temporary" ? DateTime.UtcNow.AddDays(1) : null };
        if (restriction == "none")
            ban = null;
        bans.Provider.ExecuteAsync<Task<UserBan?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(ban));

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(new LoginRequest { UserName = UserName, Password = Password }));

        // Assert
        var expected = restriction switch
        {
            "none" => StringConstants.AccountLockedOut,
            "permanent" => string.Format(null, StringConstants.BannedPermanently, "restriction-reason"),
            _ => string.Format(null, StringConstants.BannedTemporarily, ban!.BannedUntil, "restriction-reason"),
        };
        Assert.Equal(expected, error.Message);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("expired")]
    [InlineData("revoked")]
    [InlineData("rotated-at-expiry")]
    [InlineData("deleted-rotated")]
    public async Task RefreshTokenAsync_OnUnusableLookup_RejectsWithoutTermination(string category)
    {
        var now = DateTimeOffset.UtcNow;
        timeProvider.GetUtcNow().Returns(now);
        var tokens = new MockQuery<RefreshToken>();
        context.Set<RefreshToken>().Returns(tokens.Rows);
        RefreshToken? selected = new RefreshToken
        {
            UserId = UserId,
            User = new User { Id = UserId, DeletedAt = category == "deleted-rotated" ? DateTime.UnixEpoch : null },
            ExpiresAt = category switch
            {
                "expired" => now.UtcDateTime.AddDays(-1),
                "rotated-at-expiry" => now.UtcDateTime,
                _ => now.UtcDateTime.AddDays(1)
            },
            RevokedAt = category is "revoked" or "rotated-at-expiry" or "deleted-rotated" ? now.UtcDateTime.AddDays(-2) : null,
            RevokeReason = category switch
            {
                "rotated-at-expiry" or "deleted-rotated" => RevokeReason.Rotated,
                "revoked" => RevokeReason.UserRevoked,
                _ => null
            }
        };
        tokens.Provider.ExecuteAsync<Task<RefreshToken?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(category == "missing" ? null : selected));

        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = "token" }));

        Assert.Equal(StringConstants.InvalidOrExpiredRefreshToken, error.Message);
        await userManager.DidNotReceive().UpdateSecurityStampAsync(Arg.Any<User>());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RefreshTokenAsync_OnActiveLookup_RotatesThenCommitsBeforeStaleCleanup()
    {
        // Arrange
        var user = new User { Id = UserId, UserName = UserName, Email = Email, SecurityStamp = "stamp" };
        var old = new RefreshToken { Id = 146L, UserId = UserId, User = user, ExpiresAt = DateTime.UtcNow.AddDays(1) };
        var stale = new RefreshToken { Id = 147L, UserId = UserId, ExpiresAt = DateTime.UtcNow.AddDays(-1) };
        var tokens = new MockQuery<RefreshToken>(stale);
        context.Set<RefreshToken>().Returns(tokens.Rows);
        tokens.Provider.ExecuteAsync<Task<RefreshToken?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<RefreshToken?>(old));
        userManager.GetRolesAsync(user).Returns(new List<string>());
        var transaction = MockDbContext.Transaction(context);
        RefreshToken? added = null;
        tokens.Rows.When(set => set.Add(Arg.Any<RefreshToken>())).Do(call => added = call.Arg<RefreshToken>());
        var committed = false;
        transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(_ => { committed = true; return Task.CompletedTask; });
        tokens.Rows.When(set => set.RemoveRange(Arg.Any<IEnumerable<RefreshToken>>())).Do(_ => Assert.True(committed));

        // Act
        var result = await sut.RefreshTokenAsync(new RefreshTokenRequest { RefreshToken = "token" });

        // Assert
        Assert.NotNull(old.RevokedAt);
        Assert.Equal(RevokeReason.Rotated, old.RevokeReason);
        Assert.NotNull(added);
        Assert.Equal(UserId, added.UserId);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(result.RefreshToken))), added.Token);
        tokens.Rows.Received(1).RemoveRange(Arg.Is<IEnumerable<RefreshToken>>(items => items.Contains(stale)));
        await context.Received(3).SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LogoutAsync_OnStampFailure_DoesNotRevokeOrCommit()
    {
        var user = new User { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        userManager.UpdateSecurityStampAsync(user).Returns(Failure("ConcurrencyFailure", "private-details"));
        var transaction = MockDbContext.Transaction(context);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.LogoutAsync());

        Assert.DoesNotContain("private-details", error.Message);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public async Task PasswordChangeOrReset_OnSuccess_RevokesEverySelectedCredential(bool change, int count)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var user = new User { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        userManager.FindByEmailAsync(Email).Returns(user);
        signInManager.CheckPasswordSignInAsync(user, Password, true).Returns(SignInResult.Success);
        userManager.ChangePasswordAsync(user, Password, Password).Returns(IdentityResult.Success);
        userManager.ResetPasswordAsync(user, "proof", Password).Returns(IdentityResult.Success);
        userManager.ResetAccessFailedCountAsync(user).Returns(IdentityResult.Success);
        userManager.SetLockoutEndDateAsync(user, null).Returns(IdentityResult.Success);
        var selected = Enumerable.Range(0, count).Select(_ => new RefreshToken { UserId = UserId, ExpiresAt = DateTime.UtcNow.AddDays(1) }).ToArray();
        var tokens = new MockQuery<RefreshToken>(selected);
        context.Set<RefreshToken>().Returns(tokens.Rows);
        var transaction = MockDbContext.Transaction(context);

        // Act
        if (change)
            await sut.ChangePasswordAsync(new ChangePasswordRequest { CurrentPassword = Password, NewPassword = Password }, ct);
        else
            await sut.ResetPasswordAsync(new ResetPasswordRequest { Email = Email, Token = "proof", NewPassword = Password }, ct);

        // Assert
        Assert.All(selected, token =>
        {
            Assert.NotNull(token.RevokedAt);
            Assert.Equal(RevokeReason.SecurityRevocation, token.RevokeReason);
        });
        await context.Received(count == 0 ? 0 : 1).SaveChangesAsync(ct);
        await transaction.Received(1).CommitAsync(ct);
    }

    [Theory]
    [InlineData(false, AppRoles.Admin)]
    [InlineData(true, AppRoles.User)]
    public async Task RegisterAsync_OnSuccess_CreatesSelectedMembershipAndCommitsCredentials(bool hasUsers, string role)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var ct = cancellation.Token;
        var transaction = PrepareRegistration(hasUsers);
        User? created = null;
        RefreshToken? stored = null;
        var tokens = Substitute.For<DbSet<RefreshToken>>();
        context.Set<RefreshToken>().Returns(tokens);
        tokens.When(set => set.Add(Arg.Any<RefreshToken>())).Do(call => stored = call.Arg<RefreshToken>());
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(call =>
        {
            created = call.Arg<User>();
            created.Id = UserId;
            created.SecurityStamp = "stamp";
            return IdentityResult.Success;
        });
        userManager.AddToRoleAsync(Arg.Any<User>(), role).Returns(IdentityResult.Success);
        userManager.GetRolesAsync(Arg.Any<User>()).Returns(new List<string> { role });
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };
        var before = DateTime.UtcNow;

        // Act
        var response = await sut.RegisterAsync(request, ct);

        // Assert
        Assert.NotNull(created);
        Assert.Equal(UserName, created.UserName);
        Assert.Equal(Email, created.Email);
        Assert.InRange(created.CreatedAt, before, DateTime.UtcNow);
        await userManager.Received(1).AddToRoleAsync(created, role);
        Assert.NotNull(stored);
        Assert.Equal(UserId, stored.UserId);
        Assert.Equal(0L, stored.Id);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(response.RefreshToken))), stored.Token);
        Assert.InRange(stored.ExpiresAt, before.AddDays(settings.RefreshTokenExpirationDays), DateTime.UtcNow.AddDays(settings.RefreshTokenExpirationDays));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);
        Assert.Equal(UserId.ToString(CultureInfo.InvariantCulture), jwt.Subject);
        Assert.Equal(role, Assert.Single(jwt.Claims, claim => claim.Type == ClaimTypes.Role).Value);
        Assert.Equal(jwt.ValidTo, response.ExpiresAt);
        await context.Database.Received(1).BeginTransactionAsync(ct);
        await context.Received(2).SaveChangesAsync(ct);
        await transaction.Received(1).CommitAsync(ct);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "stamp")]
    [InlineData(2, "stamp")]
    public async Task LoginAsync_OnSuccessfulProof_MapsEveryRoleAndOptionalStamp(int roleCount, string? stamp)
    {
        // Arrange
        var user = new User { Id = UserId, UserName = UserName, Email = Email, SecurityStamp = stamp };
        var roles = new[] { AppRoles.User, AppRoles.Moderator }.Take(roleCount).ToList();
        signInManager.PasswordSignInAsync(user, Password, false, true).Returns(SignInResult.Success);
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.GetRolesAsync(user).Returns(roles);
        var tokens = Substitute.For<DbSet<RefreshToken>>();
        context.Set<RefreshToken>().Returns(tokens);
        var transaction = MockDbContext.Transaction(context);

        // Act
        var response = await sut.LoginAsync(new LoginRequest { UserName = UserName, Password = Password });

        // Assert
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);
        Assert.Equal(UserId.ToString(CultureInfo.InvariantCulture), jwt.Subject);
        Assert.Equal(Email, Assert.Single(jwt.Claims, claim => claim.Type == JwtRegisteredClaimNames.Email).Value);
        Assert.Equal(UserName, Assert.Single(jwt.Claims, claim => claim.Type == StringConstants.UserNameClaim).Value);
        Assert.Equal(stamp ?? string.Empty, Assert.Single(jwt.Claims, claim => claim.Type == StringConstants.SecurityStampClaim).Value);
        Assert.Equal(roles, jwt.Claims.Where(claim => claim.Type == ClaimTypes.Role).Select(claim => claim.Value));
        tokens.Received(1).Add(Arg.Is<RefreshToken>(token => token.UserId == UserId));
        await context.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("locked")]
    [InlineData("two-factor")]
    [InlineData("not-allowed")]
    public async Task LoginAsync_OnUnsuccessfulSignIn_CommitsBeforeAuthenticationFailure(string outcome)
    {
        // Arrange
        var user = new User { Id = UserId };
        userManager.FindByNameAsync(UserName).Returns(user);
        signInManager.PasswordSignInAsync(user, Password, false, true).Returns(outcome switch
        {
            "locked" => SignInResult.LockedOut,
            "two-factor" => SignInResult.TwoFactorRequired,
            "not-allowed" => SignInResult.NotAllowed,
            _ => SignInResult.Failed
        });
        var transaction = MockDbContext.Transaction(context);

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.LoginAsync(
            new LoginRequest { UserName = UserName, Password = Password }));

        // Assert
        Assert.Equal(StringConstants.InvalidUsernameOrPassword, error.Message);
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await userManager.DidNotReceive().GetRolesAsync(Arg.Any<User>());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("sign-in")]
    [InlineData("save")]
    [InlineData("commit")]
    public async Task LoginAsync_OnRequiredWriteFailure_PropagatesOriginalException(string failure)
    {
        // Arrange
        var user = new User { Id = UserId, UserName = UserName, Email = Email };
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.GetRolesAsync(user).Returns(new List<string>());
        var tokens = Substitute.For<DbSet<RefreshToken>>();
        context.Set<RefreshToken>().Returns(tokens);
        var transaction = MockDbContext.Transaction(context);
        var expected = new InvalidOperationException("write-failure");
        signInManager.PasswordSignInAsync(user, Password, false, true).Returns(_ => failure == "sign-in"
            ? throw expected : SignInResult.Success);
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => failure == "save"
            ? throw expected : Task.FromResult(1));
        transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(_ => throw expected);

        // Act
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.LoginAsync(
            new LoginRequest { UserName = UserName, Password = Password }));

        // Assert
        Assert.Same(expected, error);
        await transaction.Received(failure == "commit" ? 1 : 0).CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    public static TheoryData<string[], Type, string?> MixedRegistrationErrors => new()
    {
        { ["DuplicateEmail", "PasswordBlocked", "DuplicateUserName"], typeof(ConflictException), StringConstants.UsernameAlreadyInUse },
        { ["PasswordBlocked", "DuplicateEmail"], typeof(ConflictException), StringConstants.EmailAlreadyInUse },
        { ["InvalidUserName", "PasswordBlocked"], typeof(PasswordValidationException), null },
    };

    [Theory]
    [MemberData(nameof(MixedRegistrationErrors))]
    public async Task RegisterAsync_OnMixedIdentityErrors_AppliesFailurePrecedence(string[] codes, Type expectedType, string? message)
    {
        // Arrange
        PrepareRegistration();
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(IdentityResult.Failed(
            codes.Select(code => new IdentityError { Code = code, Description = "error:" + code }).ToArray()));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act
        var error = await Record.ExceptionAsync(() => sut.RegisterAsync(request));

        // Assert
        Assert.IsType(expectedType, error);
        if (error is PasswordValidationException password)
            Assert.Equal(codes.Select(code => "error:" + code), password.Errors);
        else
            Assert.Equal(message, error.Message);
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<User>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData("nul")]
    [InlineData("overflow")]
    public async Task RegisterAsync_OnInvalidNormalizedName_RejectsBeforeAccountCreation(string category)
    {
        // Arrange
        userManager.NormalizeName(UserName).Returns(category == "nul" ? "name\0" : new string('n', 257));
        var request = new RegisterRequest { UserName = UserName, Email = Email, Password = Password };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.RegisterAsync(request));
        await userManager.DidNotReceive().CreateAsync(Arg.Any<User>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PasswordRecovery_OnInvalidNormalizedEmail_RejectsBeforeLookup(bool reset)
    {
        // Arrange
        userManager.NormalizeEmail(Email).Returns("email\0");
        Func<Task> action = reset
            ? () => sut.ResetPasswordAsync(new ResetPasswordRequest { Email = Email, Token = "token", NewPassword = Password })
            : () => sut.ForgotPasswordAsync(new ForgotPasswordRequest { Email = Email });

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(action);
        await userManager.DidNotReceive().FindByEmailAsync(Arg.Any<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangePasswordAsync_OnMultipleValidators_AggregatesFailuresWithoutCheckingProof(bool firstPasses)
    {
        // Arrange
        var user = new User { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        var first = Substitute.For<IPasswordValidator<User>>();
        var second = Substitute.For<IPasswordValidator<User>>();
        first.ValidateAsync(userManager, user, Password).Returns(firstPasses ? IdentityResult.Success : Failure("PasswordFirst", "first"));
        second.ValidateAsync(userManager, user, Password).Returns(Failure("PasswordSecond", "second"));
        userManager.PasswordValidators.Add(first);
        userManager.PasswordValidators.Add(second);

        // Act
        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = Password, NewPassword = Password }));

        // Assert
        string[] expected = firstPasses ? ["second"] : ["first", "second"];
        Assert.Equal(expected, error.Errors);
        await first.Received(1).ValidateAsync(userManager, user, Password);
        await second.Received(1).ValidateAsync(userManager, user, Password);
        Assert.Empty(signInManager.ReceivedCalls());
    }

    [Fact]
    public async Task ChangePasswordAsync_OnPassingValidator_ChecksCurrentProof()
    {
        // Arrange
        var user = new User { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        var validator = Substitute.For<IPasswordValidator<User>>();
        validator.ValidateAsync(userManager, user, Password).Returns(IdentityResult.Success);
        userManager.PasswordValidators.Add(validator);
        signInManager.CheckPasswordSignInAsync(user, Password, true).Returns(SignInResult.Failed);

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = Password, NewPassword = Password }));

        // Assert
        Assert.Equal(StringConstants.IncorrectCurrentPassword, error.Message);
        await signInManager.Received(1).CheckPasswordSignInAsync(user, Password, true);
    }

    [Fact]
    public async Task ChangePasswordAsync_OnIdentityFailureAfterProof_ReturnsErrorsWithoutCommit()
    {
        // Arrange
        var user = new User { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        signInManager.CheckPasswordSignInAsync(user, Password, true).Returns(SignInResult.Success);
        userManager.ChangePasswordAsync(user, Password, Password).Returns(Failure("PasswordRejected", "rejected-after-proof"));
        var transaction = Substitute.For<IDbContextTransaction>();
        var database = Substitute.For<DatabaseFacade>(context);
        database.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(transaction);
        context.Database.Returns(database);

        // Act
        var error = await Assert.ThrowsAsync<PasswordValidationException>(() => sut.ChangePasswordAsync(
            new ChangePasswordRequest { CurrentPassword = Password, NewPassword = Password }));

        // Assert
        Assert.Equal("rejected-after-proof", Assert.Single(error.Errors));
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task RegisterAsync_OnMembershipFailure_ReturnsValidationWithoutIssuanceOrCommit()
    {
        // Arrange
        var transaction = PrepareRegistration(false);
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(IdentityResult.Success);
        userManager.AddToRoleAsync(Arg.Any<User>(), AppRoles.Admin).Returns(Failure("Rejected", "membership-rejected"));

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.RegisterAsync(
            new RegisterRequest { UserName = UserName, Email = Email, Password = Password }));

        // Assert
        Assert.Equal("membership-rejected", error.Message);
        await userManager.DidNotReceive().GetRolesAsync(Arg.Any<User>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RegisterAsync_OnPreCommitConcurrency_ReturnsConflictWithoutRetry(bool afterCreation)
    {
        // Arrange
        var transaction = PrepareRegistration(false);
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(call =>
        {
            call.Arg<User>().Id = UserId;
            return IdentityResult.Success;
        });
        userManager.AddToRoleAsync(Arg.Any<User>(), AppRoles.Admin).Returns(IdentityResult.Success);
        userManager.GetRolesAsync(Arg.Any<User>()).Returns(new List<string> { AppRoles.Admin });
        context.Set<RefreshToken>().Returns(Substitute.For<DbSet<RefreshToken>>());
        int saves = 0;
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            int save = ++saves;
            if (save == (afterCreation ? 2 : 1))
                throw new DbUpdateConcurrencyException();
            return Task.FromResult(1);
        });

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.RegisterAsync(
            new RegisterRequest { UserName = UserName, Email = Email, Password = Password }));

        // Assert
        Assert.Equal(StringConstants.AccountChangedConcurrently, error.Message);
        await context.Database.Received(1).BeginTransactionAsync(Arg.Any<CancellationToken>());
        await userManager.Received(afterCreation ? 1 : 0).CreateAsync(Arg.Any<User>(), Password);
        await context.Received(afterCreation ? 2 : 1).SaveChangesAsync(Arg.Any<CancellationToken>());
        context.ChangeTracker.DidNotReceive().Clear();
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task RegisterAsync_OnPreCommitCollision_ClassifiesCommittedDuplicatesWithoutRetry(bool username, bool email)
    {
        // Arrange
        var transaction = PrepareRegistration(false);
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(username), Task.FromResult(email));
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<int>(new DbUpdateConcurrencyException()));

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.RegisterAsync(
            new RegisterRequest { UserName = UserName, Email = Email, Password = Password }));

        // Assert
        Assert.Equal(username ? StringConstants.UsernameAlreadyInUse : StringConstants.EmailAlreadyInUse, error.Message);
        await transaction.Received(1).DisposeAsync();
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await context.Database.Received(1).BeginTransactionAsync(Arg.Any<CancellationToken>());
        await userManager.DidNotReceive().CreateAsync(Arg.Any<User>(), Arg.Any<string>());
        await users.Provider.Received(username ? 1 : 2).ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>());
        context.ChangeTracker.DidNotReceive().Clear();
    }

    [Fact]
    public async Task RegisterAsync_OnCommitConcurrency_DoesNotRetryPossiblyCommittedRegistration()
    {
        // Arrange
        var transaction = PrepareRegistration(false);
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(call =>
        {
            call.Arg<User>().Id = UserId;
            return IdentityResult.Success;
        });
        userManager.AddToRoleAsync(Arg.Any<User>(), AppRoles.Admin).Returns(IdentityResult.Success);
        userManager.GetRolesAsync(Arg.Any<User>()).Returns(new List<string> { AppRoles.Admin });
        context.Set<RefreshToken>().Returns(Substitute.For<DbSet<RefreshToken>>());
        transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(new DbUpdateConcurrencyException()));

        // Act
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => sut.RegisterAsync(
            new RegisterRequest { UserName = UserName, Email = Email, Password = Password }));

        // Assert
        await userManager.Received(1).CreateAsync(Arg.Any<User>(), Password);
        await context.Database.Received(1).BeginTransactionAsync(Arg.Any<CancellationToken>());
        context.ChangeTracker.DidNotReceive().Clear();
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("missing-id")]
    [InlineData("missing-account")]
    [InlineData("deleted")]
    public async Task AssignRoleAsync_OnInvalidActor_RejectsBeforeTargetLookup(string condition)
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        if (condition == "missing-id")
            authContext.UserId.Returns((long?)null);
        else
            userManager.FindByIdAsync((UserId + 1).ToString(CultureInfo.InvariantCulture)).Returns(
                condition == "deleted" ? new User { Id = UserId + 1, DeletedAt = DateTime.UnixEpoch } : null);

        // Act
        await Assert.ThrowsAsync<AuthenticationException>(() => sut.AssignRoleAsync(
            new AssignRoleRequest { UserId = UserId, Role = AppRoles.Moderator }));

        // Assert
        await userManager.DidNotReceive().FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture));
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<User>(), Arg.Any<string>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("register")]
    [InlineData("reset")]
    [InlineData("change")]
    [InlineData("role")]
    public async Task AccountWrite_OnCancelledRequest_StopsBeforeIdentityLookupOrWrite(string operation)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var ct = cancellation.Token;
        Func<Task> action = operation switch
        {
            "register" => () => sut.RegisterAsync(new RegisterRequest { UserName = UserName, Email = Email, Password = Password }, ct),
            "reset" => () => sut.ResetPasswordAsync(new ResetPasswordRequest { Email = Email, Token = "proof", NewPassword = Password }, ct),
            "change" => () => sut.ChangePasswordAsync(new ChangePasswordRequest { CurrentPassword = Password, NewPassword = Password }, ct),
            _ => () => sut.AssignRoleAsync(new AssignRoleRequest { UserId = UserId, Role = AppRoles.User }, ct),
        };

        // Act
        var error = await Assert.ThrowsAsync<OperationCanceledException>(action);

        // Assert
        Assert.Equal(ct, error.CancellationToken);
        await userManager.DidNotReceive().FindByEmailAsync(Arg.Any<string>());
        await userManager.DidNotReceive().FindByIdAsync(Arg.Any<string>());
        await userManager.DidNotReceive().CreateAsync(Arg.Any<User>(), Arg.Any<string>());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AssignRoleAsync_OnMissingAdminAuthority_RejectsBeforeTargetLookup(bool policyPermits)
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        authContext.IsAuthorizedAsync(AppPolicies.RequireAdmin).Returns(policyPermits);
        userManager.IsInRoleAsync(Arg.Is<User>(user => user.Id == UserId + 1), AppRoles.Admin).Returns(false);

        // Act
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.AssignRoleAsync(
            new AssignRoleRequest { UserId = UserId, Role = AppRoles.Moderator }));

        // Assert
        await userManager.DidNotReceive().FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture));
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<User>(), Arg.Any<string>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(AppRoles.Admin)]
    [InlineData(AppRoles.Moderator)]
    [InlineData(AppRoles.User)]
    public async Task AssignRoleAsync_OnSelfTarget_RejectsEveryRoleWithoutWriting(string role)
    {
        // Arrange
        var transaction = PrepareRoleAssignment();

        // Act
        var error = await Assert.ThrowsAsync<AuthorizationException>(() => sut.AssignRoleAsync(
            new AssignRoleRequest { UserId = UserId + 1, Role = role }));

        // Assert
        Assert.Equal(StringConstants.CannotAssignRoleToSelf, error.Message);
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<User>(), Arg.Any<string>());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignRoleAsync_OnDeletedTarget_ReturnsConflictWithoutWriting()
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var target = new User { Id = UserId, DeletedAt = DateTime.UnixEpoch };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(target);

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.AssignRoleAsync(
            new AssignRoleRequest { UserId = UserId, Role = AppRoles.User }));

        // Assert
        Assert.Equal(StringConstants.UserAlreadyDeleted, error.Message);
        await userManager.DidNotReceive().IsInRoleAsync(target, Arg.Any<string>());
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<User>(), Arg.Any<string>());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AssignRoleAsync_OnIdentityConflict_ReturnsSafeConflictWithoutAuditOrRetry()
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var target = new User { Id = UserId };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(target);
        userManager.AddToRoleAsync(target, AppRoles.Moderator).Returns(Failure("ConcurrencyFailure", "private-store-details"));

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.AssignRoleAsync(
            new AssignRoleRequest { UserId = UserId, Role = AppRoles.Moderator }));

        // Assert
        Assert.Equal(StringConstants.AccountChangedConcurrently, error.Message);
        await userManager.Received(1).AddToRoleAsync(target, AppRoles.Moderator);
        Assert.Empty(context.RoleAssignmentAudits.ReceivedCalls());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task AssignRoleAsync_OnIdentityObservingExistingRole_ReturnsFalseWithoutAuditOrWrite()
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var target = new User { Id = UserId };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(target);
        userManager.AddToRoleAsync(target, AppRoles.Moderator).Returns(Failure("UserAlreadyInRole", "Already present"));

        // Act
        var created = await sut.AssignRoleAsync(new AssignRoleRequest { UserId = UserId, Role = AppRoles.Moderator });

        // Assert
        Assert.False(created);
        await userManager.Received(1).AddToRoleAsync(target, AppRoles.Moderator);
        Assert.Empty(context.RoleAssignmentAudits.ReceivedCalls());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("ef", false)]
    [InlineData(PostgresErrorCodes.UniqueViolation, false)]
    [InlineData(PostgresErrorCodes.SerializationFailure, false)]
    [InlineData(PostgresErrorCodes.DeadlockDetected, false)]
    [InlineData(PostgresErrorCodes.SerializationFailure, true)]
    [InlineData(PostgresErrorCodes.DeadlockDetected, true)]
    public async Task AssignRoleAsync_OnStoreConflict_ReturnsSafeConflictWithoutRetry(string code, bool atCommit)
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var target = new User { Id = UserId };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(target);
        userManager.AddToRoleAsync(target, AppRoles.Moderator).Returns(IdentityResult.Success);
        Exception failure = code == "ef" ? new DbUpdateConcurrencyException("private-details")
            : new DbUpdateException("private-details", new PostgresException("private-details", "ERROR", "ERROR",
                code, constraintName: "PK_AspNetUserRoles"));
        if (atCommit)
            transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(failure));
        else
            context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<int>(failure));

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.AssignRoleAsync(
            new AssignRoleRequest { UserId = UserId, Role = AppRoles.Moderator }));

        // Assert
        Assert.Equal(StringConstants.AccountChangedConcurrently, error.Message);
        var arguments = Assert.Single(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log)
            && Equals(call.GetArguments()[0], LogLevel.Warning)).GetArguments();
        Assert.Equal(LogLevel.Warning, arguments[0]);
        Assert.Same(failure, arguments[3]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        Assert.Equal(new KeyValuePair<string, object?>[]
        {
            new("{OriginalFormat}", "Role assignment encountered a concurrent account change")
        }, state);
        await context.Database.Received(1).BeginTransactionAsync(Arg.Any<CancellationToken>());
        await userManager.Received(1).AddToRoleAsync(target, AppRoles.Moderator);
        await context.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.Received(atCommit ? 1 : 0).CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AssignRoleAsync_OnUnexpectedAuditFailure_DoesNotConvertToSuccessOrConflict(bool unrelatedUniqueViolation)
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        var target = new User { Id = UserId };
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(target);
        userManager.AddToRoleAsync(target, AppRoles.Moderator).Returns(IdentityResult.Success);
        Exception failure = unrelatedUniqueViolation
            ? new DbUpdateException("private-details", new PostgresException("private-details", "ERROR", "ERROR",
                PostgresErrorCodes.UniqueViolation, constraintName: "PK_RoleAssignmentAudits"))
            : new InvalidOperationException("private-details");
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<int>(failure));

        // Act
        var error = await Record.ExceptionAsync(() => sut.AssignRoleAsync(
            new AssignRoleRequest { UserId = UserId, Role = AppRoles.Moderator }));

        // Assert
        Assert.Same(failure, error);
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetOrRole_OnCancellationDuringLookup_DoesNotStartIdentityWrite(bool reset)
    {
        // Arrange
        PrepareRoleAssignment();
        using var cancellation = new CancellationTokenSource();
        var user = new User { Id = UserId };
        userManager.FindByEmailAsync(Email).Returns(_ =>
        {
            cancellation.Cancel();
            return Task.FromResult<User?>(user);
        });
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(_ =>
        {
            cancellation.Cancel();
            return Task.FromResult<User?>(user);
        });

        // Act
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => reset
            ? sut.ResetPasswordAsync(new ResetPasswordRequest { Email = Email, Token = "proof", NewPassword = Password }, cancellation.Token)
            : sut.AssignRoleAsync(new AssignRoleRequest { UserId = UserId, Role = AppRoles.User }, cancellation.Token));

        // Assert
        Assert.Equal(cancellation.Token, error.CancellationToken);
        await userManager.DidNotReceive().ResetPasswordAsync(Arg.Any<User>(), Arg.Any<string>(), Arg.Any<string>());
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<User>(), Arg.Any<string>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResetOrRole_OnCancellationDuringSuccessfulIdentityWrite_DoesNotCommitPartialSuccess(bool reset)
    {
        // Arrange
        var transaction = PrepareRoleAssignment();
        using var cancellation = new CancellationTokenSource();
        var user = new User { Id = UserId };
        userManager.FindByEmailAsync(Email).Returns(user);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        userManager.ResetPasswordAsync(user, "proof", Password).Returns(_ =>
        {
            cancellation.Cancel();
            return IdentityResult.Success;
        });
        userManager.AddToRoleAsync(user, AppRoles.User).Returns(_ =>
        {
            cancellation.Cancel();
            return IdentityResult.Success;
        });
        var token = new RefreshToken { UserId = UserId };
        var tokens = new MockQuery<RefreshToken>(token);
        context.Set<RefreshToken>().Returns(tokens.Rows);

        // Act
        var error = await Assert.ThrowsAsync<OperationCanceledException>(() => reset
            ? sut.ResetPasswordAsync(new ResetPasswordRequest { Email = Email, Token = "proof", NewPassword = Password }, cancellation.Token)
            : sut.AssignRoleAsync(new AssignRoleRequest { UserId = UserId, Role = AppRoles.User }, cancellation.Token));

        // Assert
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Null(token.RevokedAt);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task RegisterAsync_OnCancellationDuringAccountCreation_DoesNotAddMembershipOrCommit()
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var transaction = PrepareRegistration();
        userManager.CreateAsync(Arg.Any<User>(), Password).Returns(_ =>
        {
            cancellation.Cancel();
            return IdentityResult.Success;
        });

        // Act
        await Assert.ThrowsAsync<OperationCanceledException>(() => sut.RegisterAsync(
            new RegisterRequest { UserName = UserName, Email = Email, Password = Password }, cancellation.Token));

        // Assert
        await userManager.DidNotReceive().AddToRoleAsync(Arg.Any<User>(), Arg.Any<string>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PasswordCheck_OnCancellationAfterCountedFailure_CommitsAccountingWithoutRequestToken(bool change)
    {
        // Arrange
        using var cancellation = new CancellationTokenSource();
        var user = new User { Id = UserId };
        authContext.UserId.Returns(UserId);
        userManager.FindByNameAsync(UserName).Returns(user);
        userManager.FindByIdAsync(UserId.ToString(CultureInfo.InvariantCulture)).Returns(user);
        signInManager.PasswordSignInAsync(user, Password, false, true).Returns(_ =>
        {
            cancellation.Cancel();
            return SignInResult.Failed;
        });
        signInManager.CheckPasswordSignInAsync(user, Password, true).Returns(_ =>
        {
            cancellation.Cancel();
            return SignInResult.Failed;
        });
        var transaction = MockDbContext.Transaction(context);

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => change
            ? sut.ChangePasswordAsync(new ChangePasswordRequest { CurrentPassword = Password, NewPassword = Password }, cancellation.Token)
            : sut.LoginAsync(new LoginRequest { UserName = UserName, Password = Password }, cancellation.Token));

        // Assert
        Assert.Equal(change ? StringConstants.IncorrectCurrentPassword : StringConstants.InvalidUsernameOrPassword, error.Message);
        await transaction.Received(1).CommitAsync(CancellationToken.None);
        await transaction.DidNotReceive().CommitAsync(cancellation.Token);
        await transaction.Received(1).DisposeAsync();
    }

    private IDbContextTransaction PrepareRoleAssignment()
    {
        var actor = new User { Id = UserId + 1 };
        authContext.UserId.Returns(actor.Id);
        authContext.IsAuthorizedAsync(AppPolicies.RequireAdmin).Returns(true);
        userManager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture)).Returns(actor);
        userManager.IsInRoleAsync(actor, AppRoles.Admin).Returns(true);
        context.Set<RoleAssignmentAudit>().Returns(Substitute.For<DbSet<RoleAssignmentAudit>>());
        return MockDbContext.Transaction(context);
    }

    private IDbContextTransaction PrepareRegistration(bool hasUsers = true)
    {
        var roles = new MockQuery<IdentityRole<long>>();
        context.Roles.Returns(roles.Rows);
        roles.Provider.ExecuteAsync<Task<IdentityRole<long>>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new IdentityRole<long>(AppRoles.Admin) { ConcurrencyStamp = "original" }));
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(hasUsers));
        return MockDbContext.Transaction(context);
    }

    private static IdentityResult Failure(string code, string description) =>
        IdentityResult.Failed(new IdentityError { Code = code, Description = description });
}
