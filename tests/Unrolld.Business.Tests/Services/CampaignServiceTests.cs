using System.Globalization;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class CampaignServiceTests
{
    private readonly AppDbContext context = MockDbContext.Create();
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly TimeProvider clock = Substitute.For<TimeProvider>();
    private readonly INotificationsService notifications = Substitute.For<INotificationsService>();
    private readonly IStoredFileService files = Substitute.For<IStoredFileService>();
    private CampaignService sut;

    public CampaignServiceTests() => sut = new CampaignService(context, authContext, clock, DateTimeZone.Utc, notifications,
        files, NullLogger<CampaignService>.Instance);

    [Theory]
    [InlineData(0, "America/Toronto", "2025-03-10T03:30:00.1234567Z", 2025, 3, 9)]
    [InlineData(1, "America/Toronto", "2025-11-03T04:30:00.1234567Z", 2025, 11, 2)]
    [InlineData(0, "America/Sao_Paulo", "2018-11-04T03:30:00.1234567Z", 2018, 11, 4)]
    [InlineData(3, "UTC", "2025-01-01T00:00:00Z", 2025, 1, 1)]
    public async Task CreateAsync_OnTrackingRetry_UsesInstanceCalendarOrReturnsTerminalConflict(int failures, string zone, string instant, int year, int month, int day)
    {
        // Arrange
        var now = DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
        clock.GetUtcNow().Returns(now);
        sut = new CampaignService(context, authContext, clock, DateTimeZoneProviders.Tzdb[zone], notifications,
            files, NullLogger<CampaignService>.Instance);
        authContext.UserId.Returns("creator");
        authContext.SecurityStamp.Returns("stamp");
        var creator = new User { Id = "creator", SecurityStamp = "stamp", UserRoles = [new() { Role = new IdentityRole("User") }] };
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<User?>(creator));
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        bans.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        var game = new Game { Id = Guid.NewGuid() };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Game?>(game));
        MockEntry.For<Game, DateTime?>(context, game);
        MockDbContext.Transaction(context);
        var transactions = Enumerable.Range(0, 3).Select(_ => Substitute.For<IDbContextTransaction>()).ToArray();
        var starts = 0;
        context.Database.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(_ => transactions[starts++]);
        var saves = 0;
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => ++saves <= failures ? Task.FromException<int>(new DbUpdateConcurrencyException()) : Task.FromResult(1));
        var campaigns = new MockQuery<Campaign>();
        context.Set<Campaign>().Returns(campaigns.Rows);
        Campaign? added = null;
        campaigns.Rows.When(set => set.Add(Arg.Any<Campaign>())).Do(call => added = call.Arg<Campaign>());
        var sessions = new MockQuery<CampaignSession>();
        context.Set<CampaignSession>().Returns(sessions.Rows);
        var request = new CreateCampaignRequest { Name = "Campaign", GameId = game.Id, IsOneshot = failures == 1 };

        // Act
        var error = await Record.ExceptionAsync(() => sut.CreateAsync(request));

        // Assert
        if (failures == 3)
        {
            Assert.IsType<ConflictException>(error);
            Assert.Null(added);
        }
        else
        {
            Assert.Null(error);
            Assert.NotNull(added);
            Assert.NotEqual(Guid.Empty, added.Id);
            Assert.Equal((request.Name, game.Id, "creator", request.IsOneshot.Value, CampaignStatus.Ongoing), (added.Name, added.GameId, added.CreatorUserId, added.IsOneshot, added.Status));
            Assert.Equal(now.UtcDateTime.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond)), added.CreatedAt);
            var participant = Assert.Single(added.Participants);
            var period = Assert.Single(participant.Periods);
            var master = Assert.Single(added.MasterAssignments);
            Assert.Equal("creator", participant.UserId);
            Assert.Equal("creator", master.UserId);
            Assert.Equal(new DateOnly(year, month, day), period.StartedOn);
            Assert.Equal(period.StartedOn, master.StartedOn);
            Assert.Equal(added.CreatedAt, period.StartedAt);
            await transactions[failures].Received(1).CommitAsync(Arg.Any<CancellationToken>());
        }
        if (request.IsOneshot == true)
            sessions.Rows.Received(1).Add(Arg.Is<CampaignSession>(item => item.CampaignId == added!.Id && item.Date == null));
        else
            sessions.Rows.DidNotReceive().Add(Arg.Any<CampaignSession>());
        Assert.Equal(Math.Min(failures + 1, 3), starts);
        foreach (var transaction in transactions.Take(failures))
            await transaction.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        foreach (var transaction in transactions.Take(starts))
            await transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("stamp")]
    [InlineData("roles")]
    [InlineData("ban")]
    public async Task CreateAsync_OnLoadedCreatorIneligible_DeniesBeforeCampaignWrite(string reason)
    {
        // Arrange
        authContext.UserId.Returns("creator");
        authContext.SecurityStamp.Returns("stamp");
        var creator = new User { Id = "creator", SecurityStamp = reason == "stamp" ? "old" : "stamp", UserRoles = reason == "roles" ? [] : [new() { Role = new IdentityRole("User") }] };
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(reason == "missing" ? null : creator));
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        bans.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(reason == "ban"));
        var transaction = MockDbContext.Transaction(context);

        // Act
        var error = await Record.ExceptionAsync(() => sut.CreateAsync(new CreateCampaignRequest { Name = "Campaign", GameId = Guid.NewGuid(), IsOneshot = true }));

        // Assert
        Assert.IsType(reason is "missing" or "stamp" ? typeof(AuthenticationException) : typeof(AuthorizationException), error);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueryAsync_OnOptionalFilters_MapsSelectedRowsAndTotals(bool filtered)
    {
        // Arrange
        var campaign = new Campaign { Id = Guid.NewGuid(), Name = "Selected", GameId = Guid.NewGuid(), Status = CampaignStatus.Ongoing, IsOneshot = true };
        var campaigns = new MockQuery<Campaign>(campaign);
        var current = new AsyncRows<CampaignCurrentRow>(new CampaignCurrentRow
        {
            Campaign = campaign,
            MasterUserId = "member",
            UserIds = ["member"],
        });
        context.Set<Campaign>().Returns(campaigns.Rows);
        campaigns.Provider.CreateQuery<CampaignCurrentRow>(Arg.Any<Expression>()).Returns(current);
        campaigns.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(5));
        var request = new CampaignQueryRequest { Page = 2, PageSize = 3, Id = filtered ? campaign.Id : null, Name = filtered ? "Selected" : null, GameId = filtered ? campaign.GameId : null, Status = filtered ? CampaignStatus.Ongoing : null, MemberUserId = filtered ? "member" : null };

        // Act
        var result = await sut.QueryAsync(request);

        // Assert
        Assert.Equal((2, 3, 5), (result.Page, result.PageSize, result.TotalCount));
        var item = Assert.Single(result.Items);
        Assert.Equal((campaign.Id, campaign.Name, campaign.GameId, "Ongoing", true), (item.Id, item.Name, item.GameId, item.Status, item.IsOneshot));
        Assert.Equal("member", item.MasterUserId);
        Assert.Equal("member", Assert.Single(item.UserIds));
    }

    [Theory]
    [InlineData("")]
    [InlineData("user\0")]
    public async Task TransferMasterAsync_OnInvalidTarget_RejectsBeforeDatabaseAccess(string userId)
    {
        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() =>
            sut.TransferMasterAsync(Guid.NewGuid(), new TransferCampaignMasterRequest { UserId = userId }));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("")]
    [InlineData("user\0")]
    public async Task SendInvitationAsync_OnInvalidTarget_RejectsBeforeDatabaseAccess(string userId)
    {
        await Assert.ThrowsAsync<BusinessValidationException>(() =>
            sut.SendInvitationAsync(Guid.NewGuid(), new SendCampaignInvitationRequest { UserId = userId }));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("")]
    [InlineData("accepted")]
    public async Task RespondToInvitationAsync_OnInvalidDecision_RejectsBeforeDatabaseAccess(string decision)
    {
        await Assert.ThrowsAsync<BusinessValidationException>(() =>
            sut.RespondToInvitationAsync(Guid.NewGuid(), new RespondToCampaignInvitationRequest { Decision = decision }));
        Assert.Empty(context.ReceivedCalls());
    }

    [Fact]
    public async Task EndParticipationForDeletedUserAsync_OnDifferentTransaction_RejectsBeforeCampaignWrite()
    {
        // Arrange
        var current = MockDbContext.Transaction(context);
        context.Database.CurrentTransaction.Returns(current);
        var other = Substitute.For<IDbContextTransaction>();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sut.EndParticipationForDeletedUserAsync("target", "actor", DateTimeOffset.UnixEpoch, other, CancellationToken.None));
        context.DidNotReceive().Set<Campaign>();
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    public static TheoryData<CreateCampaignRequest> InvalidCreation => new()
    {
        { new() { GameId = Guid.NewGuid(), IsOneshot = true } },
        { new() { Name = "Campaign", IsOneshot = false } },
        { new() { Name = "Campaign", GameId = Guid.NewGuid() } },
        { new() { Name = "Campaign\0", GameId = Guid.NewGuid(), IsOneshot = true } },
        { new() { Name = "Campaign", GameId = Guid.NewGuid(), IsOneshot = false, OneshotSessionDate = new DateOnly(2026, 1, 1) } },
    };

    [Theory]
    [MemberData(nameof(InvalidCreation))]
    public async Task CreateAsync_OnInvalidRequest_RejectsBeforeIdentityOrStorage(CreateCampaignRequest request)
    {
        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
        Assert.Empty(authContext.ReceivedCalls());
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreateAsync_OnMissingIdentityOrStamp_RejectsBeforeTracking(bool missingIdentity)
    {
        // Arrange
        authContext.UserId.Returns(missingIdentity ? null : "creator");
        authContext.SecurityStamp.Returns(missingIdentity ? "stamp" : null);
        var request = new CreateCampaignRequest { Name = "Campaign", GameId = Guid.NewGuid(), IsOneshot = false };

        // Act
        var error = await Assert.ThrowsAsync<AuthenticationException>(() => sut.CreateAsync(request));

        // Assert
        Assert.Equal(missingIdentity ? StringConstants.UserIdNotFoundInToken : StringConstants.AuthenticationRequired, error.Message);
        Assert.Empty(context.ReceivedCalls());
    }

    public static TheoryData<CampaignQueryRequest> InvalidQueries => new()
    {
        { new() { Page = 0 } },
        { new() { Name = "name\0" } },
        { new() { MemberUserId = "member\0" } },
        { new() { Status = (CampaignStatus)99 } },
    };

    [Theory]
    [MemberData(nameof(InvalidQueries))]
    public async Task QueryAsync_OnInvalidRequest_RejectsBeforeStorage(CampaignQueryRequest request)
    {
        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));
        Assert.Empty(context.ReceivedCalls());
    }
}
