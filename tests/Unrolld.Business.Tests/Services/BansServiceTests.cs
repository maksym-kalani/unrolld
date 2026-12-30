using System.Globalization;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class BansServiceTests
{
    private readonly UserManager<User> userManager = Substitute.For<UserManager<User>>(
        Substitute.For<IUserStore<User>>(), null, null, null, null, null, null, null, null);
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly AppDbContext context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
    private readonly ILogger<BansService> logger = Substitute.For<ILogger<BansService>>();
    private readonly BansService sut;

    public BansServiceTests()
    {
        sut = new BansService(userManager, context, logger, authContext, TimeProvider.System);
    }

    public static TheoryData<long, string?> InvalidBanText => new()
    {
        { 0, "reason" },
        { -1, "reason" },
        { 12L, "   " },
        { 12L, "canary\0" },
        { 12L, new string('r', 501) }
    };

    [Theory]
    [MemberData(nameof(InvalidBanText))]
    public async Task BanUserAsync_OnInvalidText_RejectsBeforeIdentity(long userId, string? reason)
    {
        // Arrange
        var request = new BanUserRequest { UserId = userId, Reason = reason! };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.BanUserAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task BanUserAsync_OnUnknownTarget_ReturnsNotFound()
    {
        // Arrange
        authContext.UserId.Returns(11L);
        userManager.FindByIdAsync("11").Returns(new User { Id = 11L });
        userManager.FindByIdAsync("12").Returns((User?)null);
        var request = new BanUserRequest { UserId = 12L, Reason = "reason" };

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.BanUserAsync(request));
    }

    [Fact]
    public async Task BanUserAsync_OnSelfBan_RejectsBeforeLookup()
    {
        // Arrange
        authContext.UserId.Returns(11L);
        var request = new BanUserRequest { UserId = 11L, Reason = "reason" };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.BanUserAsync(request));

        // Assert
        Assert.Equal(StringConstants.CannotBanSelf, error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task BanUserAsync_OnPastDeadline_RejectsBeforeLookup()
    {
        // Arrange
        authContext.UserId.Returns(11L);
        var request = new BanUserRequest { UserId = 12L, Reason = "reason", BannedUntil = DateTime.UnixEpoch };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.BanUserAsync(request));

        // Assert
        Assert.Equal(StringConstants.BannedUntilMustBeFuture, error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task BanUserAsync_OnEqualRoleRank_ReturnsForbidden()
    {
        // Arrange
        var actor = new User { Id = 11L };
        var target = new User { Id = 12L };
        authContext.UserId.Returns(actor.Id);
        userManager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture)).Returns(actor);
        userManager.FindByIdAsync(target.Id.ToString(CultureInfo.InvariantCulture)).Returns(target);
        userManager.GetRolesAsync(actor).Returns(new List<string> { AppRoles.Moderator });
        userManager.GetRolesAsync(target).Returns(new List<string> { AppRoles.Moderator });
        var request = new BanUserRequest { UserId = target.Id, Reason = "reason" };

        // Act
        var error = await Assert.ThrowsAsync<AuthorizationException>(() => sut.BanUserAsync(request));

        // Assert
        Assert.Equal(StringConstants.InsufficientPrivilegeToBan, error.Message);
    }

    public static TheoryData<long, string?> InvalidUnbanText => new()
    {
        { 0, null },
        { -1, null },
        { 12L, "canary\0" },
        { 12L, new string('r', 501) }
    };

    [Theory]
    [MemberData(nameof(InvalidUnbanText))]
    public async Task UnbanUserAsync_OnInvalidText_RejectsBeforeIdentity(long userId, string? reason)
    {
        // Arrange
        var request = new UnbanUserRequest { UserId = userId, UnbanReason = reason };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UnbanUserAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Theory]
    [InlineData(-1L, null)]
    [InlineData(null, -1L)]
    public async Task QueryAsync_OnInvalidHistoryFilter_RejectsBeforeStorage(long? userId, long? bannedByUserId)
    {
        // Arrange
        var request = new BanQueryRequest { UserId = userId, BannedByUserId = bannedByUserId };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));
    }

    [Theory]
    [InlineData("new")]
    [InlineData("replacement")]
    [InlineData("local")]
    [InlineData("unspecified")]
    [InlineData("utc")]
    public async Task BanUserAsync_OnAllowedTarget_ReplacesActiveBanAndNormalizesDeadline(string category)
    {
        // Arrange
        var target = ConfigureAllowedTarget();
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        var previous = category == "replacement" ? new UserBan { Id = 153L, UserId = target.Id, Reason = "original", BannedAt = DateTime.UnixEpoch } : null;
        var bans = new MockQuery<UserBan>(previous is null ? [] : [previous]);
        context.Set<UserBan>().Returns(bans.Rows);
        var tokens = new MockQuery<RefreshToken>();
        context.Set<RefreshToken>().Returns(tokens.Rows);
        UserBan? added = null;
        bans.Rows.When(set => set.Add(Arg.Any<UserBan>())).Do(call => added = call.Arg<UserBan>());
        var transaction = MockDbContext.Transaction(context);
        DateTime? expected = category is "local" or "unspecified" or "utc" ? DateTime.UtcNow.AddDays(1) : null;
        var input = category switch
        {
            "local" => expected!.Value.ToLocalTime(),
            "unspecified" => DateTime.SpecifyKind(expected!.Value, DateTimeKind.Unspecified),
            _ => expected,
        };

        // Act
        await sut.BanUserAsync(new BanUserRequest { UserId = target.Id, Reason = "new reason", BannedUntil = input });

        // Assert
        Assert.NotNull(added);
        Assert.Equal(0L, added.Id);
        Assert.Equal((target.Id, 11L, "new reason", expected), (added.UserId, added.BannedByUserId, added.Reason, added.BannedUntil));
        await userManager.DidNotReceive().SetLockoutEnabledAsync(Arg.Any<User>(), Arg.Any<bool>());
        await userManager.DidNotReceive().SetLockoutEndDateAsync(Arg.Any<User>(), Arg.Any<DateTimeOffset?>());
        await userManager.DidNotReceive().ResetAccessFailedCountAsync(Arg.Any<User>());
        await userManager.Received(1).UpdateSecurityStampAsync(target);
        if (previous is not null)
        {
            Assert.Equal(added.BannedAt, previous.UnbannedAt);
            Assert.Equal(11L, previous.UnbannedByUserId);
            Assert.Equal(StringConstants.SupersededByNewBan, previous.UnbanReason);
            Assert.Equal("original", previous.Reason);
        }
        await transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UnbanUserAsync_OnActiveBanLookup_RejectsOrSavesLift(bool active, bool debug)
    {
        // Arrange
        logger.IsEnabled(LogLevel.Debug).Returns(debug);
        var target = ConfigureAllowedTarget();
        var selected = active ? new UserBan { Id = 154L, UserId = target.Id, Reason = "reason" } : null;
        var bans = new MockQuery<UserBan>(selected is null ? [] : [selected]);
        context.Set<UserBan>().Returns(bans.Rows);
        var transaction = MockDbContext.Transaction(context);

        // Act
        var error = await Record.ExceptionAsync(() => sut.UnbanUserAsync(new UnbanUserRequest { UserId = target.Id, UnbanReason = "lift" }));

        // Assert
        if (!active)
            Assert.IsType<BusinessValidationException>(error);
        else
        {
            Assert.Null(error);
            Assert.NotNull(selected!.UnbannedAt);
            Assert.Equal((11L, "lift"), (selected.UnbannedByUserId, selected.UnbanReason));
            await userManager.Received(1).ResetAccessFailedCountAsync(target);
        }
        await userManager.DidNotReceive().SetLockoutEnabledAsync(Arg.Any<User>(), Arg.Any<bool>());
        await userManager.DidNotReceive().SetLockoutEndDateAsync(Arg.Any<User>(), Arg.Any<DateTimeOffset?>());
        await transaction.Received(active ? 1 : 0).CommitAsync(Arg.Any<CancellationToken>());
        var logs = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).ToArray();
        if (debug)
        {
            Assert.Collection(logs,
                call => Assert.Equal("Unbanning user {UserId}", Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(call.GetArguments()[2]).ToDictionary()["{OriginalFormat}"]),
                call => Assert.Equal("Unbanned user {UserId}", Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(call.GetArguments()[2]).ToDictionary()["{OriginalFormat}"]));
            Assert.All(logs, call =>
            {
                var arguments = call.GetArguments();
                Assert.Equal(LogLevel.Debug, arguments[0]);
                Assert.Equal(target.Id, Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]).ToDictionary()["UserId"]);
            });
        }
        else
            Assert.Empty(logs);
    }

    [Theory]
    [InlineData("ban-stamp")]
    [InlineData("lift-count")]
    public async Task BanOrLift_OnIdentityWriteFailure_DoesNotCommit(string operation)
    {
        // Arrange
        var target = ConfigureAllowedTarget();
        var bans = new MockQuery<UserBan>(new UserBan { UserId = target.Id });
        context.Set<UserBan>().Returns(bans.Rows);
        var transaction = MockDbContext.Transaction(context);
        var failure = IdentityResult.Failed(new IdentityError { Description = "identity-write-error" });
        if (operation == "ban-stamp")
            userManager.UpdateSecurityStampAsync(target).Returns(failure);
        else
            userManager.ResetAccessFailedCountAsync(target).Returns(failure);
        Func<Task> action = operation.StartsWith("ban", StringComparison.Ordinal)
            ? () => sut.BanUserAsync(new BanUserRequest { UserId = target.Id, Reason = "reason" })
            : () => sut.UnbanUserAsync(new UnbanUserRequest { UserId = target.Id });

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(action);

        // Assert
        Assert.Equal("identity-write-error", error.Message);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueryAsync_OnOptionalFilters_MapsSelectedBanAndPage(bool filtered)
    {
        // Arrange
        logger.IsEnabled(LogLevel.Debug).Returns(filtered);
        var ban = new UserBan { Id = 155L, UserId = 12L, User = new User { Email = "target@example.test" }, BannedByUserId = 11L, Reason = "reason" };
        var bans = new MockQuery<UserBan>(ban);
        context.Set<UserBan>().Returns(bans.Rows);
        bans.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(4));
        var request = new BanQueryRequest { Page = 2, PageSize = 3, UserId = filtered ? 12L : null, BannedByUserId = filtered ? 11L : null, ActiveOnly = filtered };

        // Act
        var result = await sut.QueryAsync(request);

        // Assert
        Assert.Equal((2, 3, 4), (result.Page, result.PageSize, result.TotalCount));
        var item = Assert.Single(result.Items);
        Assert.Equal((ban.Id, 12L, "target@example.test", "reason"), (item.Id, item.UserId, item.UserEmail, item.Reason));
        var logs = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).ToArray();
        Assert.Equal(filtered ? 2 : 1, logs.Length);
        Assert.All(logs, call => Assert.Equal(LogLevel.Debug, call.GetArguments()[0]));
        Assert.Equal("Querying user bans", Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(logs[0].GetArguments()[2]).ToDictionary()["{OriginalFormat}"]);
        if (filtered)
        {
            var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(logs[1].GetArguments()[2]).ToDictionary();
            Assert.Equal("Retrieved {Count} of {Total} user bans", state["{OriginalFormat}"]);
            Assert.Equal(result.Items.Count, state["Count"]);
            Assert.Equal(result.TotalCount, state["Total"]);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BanOrLift_OnDeletedTarget_RejectsBeforeTransactionOrIdentityWrites(bool lift)
    {
        // Arrange
        var target = ConfigureAllowedTarget();
        target.DeletedAt = DateTime.UtcNow;
        Func<Task> action = lift
            ? () => sut.UnbanUserAsync(new UnbanUserRequest { UserId = target.Id })
            : () => sut.BanUserAsync(new BanUserRequest { UserId = target.Id, Reason = "reason" });

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(action);

        // Assert
        Assert.Equal(StringConstants.UserAlreadyDeleted, error.Message);
        Assert.Empty(context.ReceivedCalls());
        await userManager.DidNotReceive().UpdateSecurityStampAsync(Arg.Any<User>());
        await userManager.DidNotReceive().ResetAccessFailedCountAsync(Arg.Any<User>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BanOrLift_OnMultipleActiveRows_RejectsBeforeMutation(bool lift)
    {
        // Arrange
        var target = ConfigureAllowedTarget();
        var first = new UserBan { Id = 1, UserId = target.Id, Reason = "first" };
        var second = new UserBan { Id = 2, UserId = target.Id, Reason = "second" };
        var bans = new MockQuery<UserBan>(first, second);
        context.Set<UserBan>().Returns(bans.Rows);
        var transaction = MockDbContext.Transaction(context);
        Func<Task> action = lift
            ? () => sut.UnbanUserAsync(new UnbanUserRequest { UserId = target.Id })
            : () => sut.BanUserAsync(new BanUserRequest { UserId = target.Id, Reason = "reason" });

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(action);

        // Assert
        Assert.Equal(StringConstants.MultipleActiveBans, error.Message);
        Assert.All(new[] { first, second }, row =>
        {
            Assert.Null(row.UnbannedAt);
            Assert.Null(row.UnbannedByUserId);
            Assert.Null(row.UnbanReason);
        });
        bans.Rows.DidNotReceive().Add(Arg.Any<UserBan>());
        await userManager.DidNotReceive().UpdateSecurityStampAsync(Arg.Any<User>());
        await userManager.DidNotReceive().ResetAccessFailedCountAsync(Arg.Any<User>());
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    private User ConfigureAllowedTarget()
    {
        var actor = new User { Id = 11L };
        var target = new User { Id = 12L };
        authContext.UserId.Returns(actor.Id);
        userManager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture)).Returns(actor);
        userManager.FindByIdAsync(target.Id.ToString(CultureInfo.InvariantCulture)).Returns(target);
        userManager.GetRolesAsync(actor).Returns(new List<string> { AppRoles.Admin });
        userManager.GetRolesAsync(target).Returns(new List<string> { AppRoles.User });
        userManager.UpdateSecurityStampAsync(target).Returns(IdentityResult.Success);
        userManager.ResetAccessFailedCountAsync(target).Returns(IdentityResult.Success);
        return target;
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task BanOrLift_OnMissingActor_RejectsBeforeTargetLookup(bool lift, bool missingClaim)
    {
        // Arrange
        authContext.UserId.Returns(missingClaim ? null : 11L);
        userManager.FindByIdAsync("11").Returns((User?)null);
        Func<Task> action = lift
            ? () => sut.UnbanUserAsync(new UnbanUserRequest { UserId = 12L })
            : () => sut.BanUserAsync(new BanUserRequest { UserId = 12L, Reason = "reason" });

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(action);
        await userManager.DidNotReceive().FindByIdAsync("12");
        if (missingClaim)
            Assert.Empty(userManager.ReceivedCalls());
        else
            await userManager.Received(1).FindByIdAsync("11");
    }

    [Fact]
    public async Task UnbanUserAsync_OnUnknownTarget_ReturnsNotFound()
    {
        // Arrange
        authContext.UserId.Returns(11L);
        userManager.FindByIdAsync("11").Returns(new User { Id = 11L });
        userManager.FindByIdAsync("12").Returns((User?)null);

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.UnbanUserAsync(new UnbanUserRequest { UserId = 12L }));
    }

    [Theory]
    [InlineData(false, "Moderator", "Admin")]
    [InlineData(true, "User", "Admin")]
    [InlineData(false, "", "")]
    [InlineData(false, "User", "")]
    [InlineData(true, "Visitor", "User")]
    public async Task BanOrLift_OnHigherOrUnprivilegedTarget_DeniesByRoleRank(bool lift, string actorRole, string targetRole)
    {
        // Arrange
        var actor = new User { Id = 11L };
        var target = new User { Id = 12L };
        authContext.UserId.Returns(actor.Id);
        userManager.FindByIdAsync(actor.Id.ToString(CultureInfo.InvariantCulture)).Returns(actor);
        userManager.FindByIdAsync(target.Id.ToString(CultureInfo.InvariantCulture)).Returns(target);
        userManager.GetRolesAsync(actor).Returns(actorRole.Length == 0 ? new List<string>() : [actorRole]);
        userManager.GetRolesAsync(target).Returns(targetRole.Length == 0 ? new List<string>() : [targetRole]);
        Func<Task> action = lift
            ? () => sut.UnbanUserAsync(new UnbanUserRequest { UserId = target.Id })
            : () => sut.BanUserAsync(new BanUserRequest { UserId = target.Id, Reason = "reason" });

        // Act
        var error = await Assert.ThrowsAsync<AuthorizationException>(action);

        // Assert
        Assert.Equal(StringConstants.InsufficientPrivilegeToBan, error.Message);
    }
}
