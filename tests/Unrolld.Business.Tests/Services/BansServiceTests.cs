using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;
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
    private readonly UserManager<AppUser> userManager = Substitute.For<UserManager<AppUser>>(
        Substitute.For<IUserStore<AppUser>>(), null, null, null, null, null, null, null, null);
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly BansService sut;

    public BansServiceTests()
    {
        var context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        var database = Substitute.For<DatabaseFacade>(context);
        context.Database.Returns(database);
        database.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(Substitute.For<IDbContextTransaction>());
        var bans = Substitute.For<DbSet<UserBan>, IQueryable<UserBan>>();
        var query = (IQueryable<UserBan>)bans;
        var provider = Substitute.For<IAsyncQueryProvider>();
        query.Provider.Returns(provider);
        query.Expression.Returns(Array.Empty<UserBan>().AsQueryable().Expression);
        provider.CreateQuery<UserBan>(Arg.Any<Expression>()).Returns(bans);
        provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        context.UserBans.Returns(bans);
        authContext.SecurityStamp.Returns("stamp");
        sut = new BansService(userManager, context, Substitute.For<ILogger<BansService>>(), authContext);
    }

    public static TheoryData<string?, string?> InvalidBanText => new()
    {
        { null, "reason" },
        { "canary\0", "reason" },
        { "target", "   " },
        { "target", "canary\0" },
        { "target", new string('r', 501) }
    };

    [Theory]
    [MemberData(nameof(InvalidBanText))]
    public async Task BanUserAsync_OnInvalidText_RejectsBeforeIdentity(string? userId, string? reason)
    {
        // Arrange
        var request = new BanUserRequest { UserId = userId!, Reason = reason! };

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
        authContext.UserId.Returns("actor");
        userManager.FindByIdAsync("actor").Returns(new AppUser { Id = "actor", SecurityStamp = "stamp" });
        userManager.FindByIdAsync("target").Returns((AppUser?)null);
        var request = new BanUserRequest { UserId = "target", Reason = "reason" };

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.BanUserAsync(request));
    }

    [Fact]
    public async Task BanUserAsync_OnSelfBan_RejectsBeforeLookup()
    {
        // Arrange
        authContext.UserId.Returns("actor");
        var request = new BanUserRequest { UserId = "actor", Reason = "reason" };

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
        authContext.UserId.Returns("actor");
        var request = new BanUserRequest { UserId = "target", Reason = "reason", BannedUntil = DateTime.UnixEpoch };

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
        var actor = new AppUser { Id = "actor", SecurityStamp = "stamp" };
        var target = new AppUser { Id = "target" };
        authContext.UserId.Returns(actor.Id);
        userManager.FindByIdAsync(actor.Id).Returns(actor);
        userManager.FindByIdAsync(target.Id).Returns(target);
        userManager.GetRolesAsync(actor).Returns(new List<string> { AppRoles.Moderator });
        userManager.GetRolesAsync(target).Returns(new List<string> { AppRoles.Moderator });
        var request = new BanUserRequest { UserId = target.Id, Reason = "reason" };

        // Act
        var error = await Assert.ThrowsAsync<AuthorizationException>(() => sut.BanUserAsync(request));

        // Assert
        Assert.Equal(StringConstants.InsufficientPrivilegeToBan, error.Message);
    }

    public static TheoryData<string?, string?> InvalidUnbanText => new()
    {
        { "", null },
        { "canary\0", null },
        { "target", "canary\0" },
        { "target", new string('r', 501) }
    };

    [Theory]
    [MemberData(nameof(InvalidUnbanText))]
    public async Task UnbanUserAsync_OnInvalidText_RejectsBeforeIdentity(string? userId, string? reason)
    {
        // Arrange
        var request = new UnbanUserRequest { UserId = userId!, UnbanReason = reason };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UnbanUserAsync(request));

        // Assert
        Assert.DoesNotContain("canary", error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Theory]
    [InlineData("target\0", null)]
    [InlineData(null, "issuer\0")]
    public async Task QueryAsync_OnInvalidHistoryFilter_RejectsBeforeStorage(string? targetUserId, string? issuerUserId)
    {
        // Arrange
        var request = new BanQueryRequest { TargetUserId = targetUserId, IssuerUserId = issuerUserId };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));
    }
}
