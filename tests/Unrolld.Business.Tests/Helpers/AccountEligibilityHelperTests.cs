using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Helpers;

public sealed class AccountEligibilityHelperTests
{
    [Theory]
    [InlineData(AppRoles.User, true)]
    [InlineData(AppRoles.Moderator, false)]
    [InlineData(AppRoles.Admin, false)]
    public async Task LoadAsync_OnRecognizedRole_ReturnsLoadedUserIncludingLockedOutAccount(string role, bool lockedOut)
    {
        // Arrange
        using var context = MockDbContext.Create();
        using var cancellation = new CancellationTokenSource();
        var now = DateTime.UnixEpoch;
        var user = new User
        {
            Id = "member",
            SecurityStamp = "stamp",
            LockoutEnabled = lockedOut,
            LockoutEnd = lockedOut ? DateTimeOffset.MaxValue : null,
            UserRoles = [new() { Role = new IdentityRole("Unknown") }, new() { Role = new IdentityRole(role) }],
        };
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), cancellation.Token)
            .Returns(Task.FromResult<User?>(user));
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        bans.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), cancellation.Token).Returns(Task.FromResult(false));

        // Act
        var result = await AccountEligibilityHelper.LoadAsync(context, user.Id, "stamp", now, cancellation.Token);

        // Assert
        Assert.Same(user, result);
        await bans.Provider.Received(1).ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), cancellation.Token);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task LoadAsync_OnUnrecognizedRole_DeniesWithoutBanLookup()
    {
        // Arrange
        using var context = MockDbContext.Create();
        var user = new User
        {
            Id = "member",
            SecurityStamp = "stamp",
            UserRoles = [new() { Role = new IdentityRole("Unknown") }],
        };
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<User?>(user));

        // Act
        var error = await Assert.ThrowsAsync<AuthorizationException>(() =>
            AccountEligibilityHelper.LoadAsync(context, user.Id, "stamp", DateTime.UnixEpoch, CancellationToken.None));

        // Assert
        Assert.Equal(StringConstants.InsufficientPermissions, error.Message);
        context.DidNotReceive().Set<UserBan>();
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
