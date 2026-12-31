using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using NSubstitute;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class NotificationsServiceTests
{
    private readonly AppDbContext context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly TimeProvider clock = Substitute.For<TimeProvider>();
    private readonly DatabaseFacade database;
    private readonly NotificationsService sut;

    public NotificationsServiceTests()
    {
        database = Substitute.For<DatabaseFacade>(context);
        context.Database.Returns(database);
        sut = new NotificationsService(context, authContext, clock, NodaTime.DateTimeZoneProviders.Tzdb["Europe/Kyiv"]);
        context.ClearReceivedCalls();
    }

    [Fact]
    public async Task CreateAsync_OnCurrentCallerTransaction_SavesMappedNotificationWithoutOwningTransaction()
    {
        // Arrange
        var transaction = Substitute.For<IDbContextTransaction>();
        database.CurrentTransaction.Returns(transaction);
        var rows = Substitute.For<DbSet<Notification>>();
        context.Set<Notification>().Returns(rows);
        Notification? added = null;
        rows.When(set => set.Add(Arg.Any<Notification>())).Do(call => added = call.Arg<Notification>());
        var now = new DateTimeOffset(2025, 1, 2, 3, 4, 5, TimeSpan.Zero);
        clock.GetUtcNow().Returns(now);
        var request = Request();
        request.Kind = NotificationKind.CampaignMasterChanged;
        request.Context = new NotificationContext
        {
            ActorUserId = 11L,
            CampaignId = 148L,
            PreviousMasterUserId = 18L,
            NewMasterUserId = 19L,
        };
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await sut.CreateAsync(request, transaction, cancellation.Token);

        // Assert
        Assert.NotNull(added);
        Assert.Equal(0L, added.Id);
        Assert.Equal(added.Id, result.Id);
        Assert.Equal(request.RecipientId, added.RecipientId);
        Assert.Equal(request.Title, added.Title);
        Assert.Equal(request.Description, added.Description);
        Assert.Equal(request.Kind, added.Kind);
        Assert.Equal(request.Context.ActorUserId, added.ActorUserId);
        Assert.Equal(request.Context.CampaignId, added.CampaignId);
        Assert.Equal(request.Context.PreviousMasterUserId, added.PreviousMasterUserId);
        Assert.Equal(request.Context.NewMasterUserId, added.NewMasterUserId);
        Assert.Equal(now.UtcDateTime, added.CreatedAt);
        Assert.Null(added.SeenAt);
        Assert.Equal("CampaignMasterChanged", result.Kind);
        Assert.Equal(request.Title, result.Title);
        Assert.Equal(request.Context.CampaignId, result.Context.CampaignId);
        Assert.Equal(request.Context.NewMasterUserId, result.Context.NewMasterUserId);
        Assert.Equal(now.UtcDateTime, result.CreatedAt);
        Assert.Equal(TimeSpan.FromHours(2), result.CreatedAtLocal.Offset);
        Assert.Equal(now, result.CreatedAtLocal);
        Assert.False(result.IsSeen);
        await context.Received(1).SaveChangesAsync(cancellation.Token);
        await database.DidNotReceive().BeginTransactionAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsync_OnAbsentOrDifferentCurrentTransaction_RejectsWithoutSaving(bool different)
    {
        // Arrange
        var supplied = Substitute.For<IDbContextTransaction>();
        database.CurrentTransaction.Returns(different ? Substitute.For<IDbContextTransaction>() : null);

        // Act
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => sut.CreateAsync(Request(), supplied, CancellationToken.None));

        // Assert
        Assert.Contains("current database transaction", error.Message, StringComparison.Ordinal);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await supplied.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsync_OnInvalidInput_ValidatesBeforeEitherTransactionPath(bool callerTransaction)
    {
        // Arrange
        var request = Request();
        request.Title = "title\0";
        var supplied = Substitute.For<IDbContextTransaction>();
        Func<Task> action = callerTransaction
            ? () => sut.CreateAsync(request, supplied, CancellationToken.None)
            : () => sut.CreateAsync(request);

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(action);
        Assert.Empty(context.ReceivedCalls());
        Assert.Empty(database.ReceivedCalls());
    }

    [Theory]
    [InlineData("page")]
    [InlineData("size")]
    [InlineData("filter")]
    public async Task QueryAsync_OnInvalidRequest_RejectsBeforeRecipientOrStorage(string field)
    {
        // Arrange
        var request = new NotificationQueryRequest
        {
            Page = field == "page" ? 0 : 1,
            PageSize = field == "size" ? 101 : 20,
            Filter = field == "filter" ? "unknown" : NotificationQueryRequest.Unseen,
        };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));
        Assert.Empty(authContext.ReceivedCalls());
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("query")]
    [InlineData("count")]
    [InlineData("seen")]
    public async Task RecipientOperation_OnMissingIdentity_RejectsBeforeStorage(string operation)
    {
        // Arrange
        authContext.UserId.Returns((long?)null);
        Func<Task> action = operation switch
        {
            "query" => () => sut.QueryAsync(new NotificationQueryRequest()),
            "count" => () => sut.CountUnseenAsync(),
            _ => () => sut.MarkAsSeenAsync(new MarkNotificationsAsSeenRequest { NotificationIds = [149L] }),
        };

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(action);
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(101)]
    public async Task MarkAsSeenAsync_OnInvalidSelection_RejectsBeforeRecipientOrStorage(int count)
    {
        // Arrange
        var request = new MarkNotificationsAsSeenRequest { NotificationIds = count < 0 ? null! : Enumerable.Repeat(150L, count).ToArray() };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.MarkAsSeenAsync(request));
        Assert.Empty(authContext.ReceivedCalls());
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("tracking-conflict")]
    [InlineData("save-conflict")]
    [InlineData("success")]
    public async Task CreateAsync_OnRecipientAndSaveOutcomes_MapsFailureOrCommits(string outcome)
    {
        // Arrange
        var user = new User { Id = 17L, ConcurrencyStamp = "before" };
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(outcome == "missing" ? null : user));
        var notifications = new MockQuery<Notification>();
        context.Set<Notification>().Returns(notifications.Rows);
        var transaction = MockDbContext.Transaction(context);
        var saves = 0;
        var failAt = outcome switch { "tracking-conflict" => 1, "save-conflict" => 2, _ => 0 };
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => ++saves == failAt
            ? Task.FromException<int>(new DbUpdateConcurrencyException("selected-failure")) : Task.FromResult(1));

        // Act
        var error = await Record.ExceptionAsync(() => sut.CreateAsync(Request()));

        // Assert
        if (outcome == "success")
        {
            Assert.Null(error);
            Assert.NotEqual("before", user.ConcurrencyStamp);
            notifications.Rows.Received(1).Add(Arg.Is<Notification>(item => item.RecipientId == 17L && item.Id == 0L));
        }
        else
            Assert.IsType(outcome == "missing" ? typeof(NotFoundException) : typeof(ConflictException), error);
        await transaction.Received(outcome == "success" ? 1 : 0).CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData("unseen", false)]
    [InlineData("all", true)]
    public async Task QueryAsync_OnFilterBranch_MapsSelectedRowsAndCount(string filter, bool populated)
    {
        // Arrange
        authContext.UserId.Returns(17L);
        clock.GetUtcNow().Returns(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Notification[] items = populated ? [new() { Id = 151L, CreatedAt = new DateTime(2025, 7, 1, 0, 0, 0, DateTimeKind.Utc), RecipientId = 17L, Title = "Title", Description = "Description", Kind = NotificationKind.NewFollower, ActorUserId = 11L, SeenAt = DateTime.UnixEpoch }] : [];
        var notifications = new MockQuery<Notification>(items);
        context.Set<Notification>().Returns(notifications.Rows);
        notifications.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(populated ? 7 : 0));
        var invitations = new MockQuery<CampaignInvitation>();
        context.Set<CampaignInvitation>().Returns(invitations.Rows);
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        var pending = new MockQuery<CampaignInvitationResponse>();
        invitations.Provider.CreateQuery<CampaignInvitationResponse>(Arg.Any<Expression>()).Returns(pending.Rows);
        var projected = new AsyncRows<NotificationQueryRow>(items.Select(item => new NotificationQueryRow { Notification = item }).ToArray());
        notifications.Provider.CreateQuery<NotificationQueryRow>(Arg.Any<Expression>()).Returns(projected);

        // Act
        var result = await sut.QueryAsync(new NotificationQueryRequest { Filter = filter, Page = 2, PageSize = 3 });

        // Assert
        Assert.Equal((2, 3, populated ? 7 : 0), (result.Page, result.PageSize, result.TotalCount));
        Assert.Equal(items.Select(item => (item.Id, item.SeenAt.HasValue)), result.Items.Select(item => (item.Id, item.IsSeen)));
        if (populated)
            Assert.Equal(TimeSpan.FromHours(3), Assert.Single(result.Items).CreatedAtLocal.Offset);
        clock.Received(1).GetUtcNow();
    }

    [Fact]
    public async Task CountUnseenAsync_OnDependencyCount_ReturnsCountWithCancellation()
    {
        // Arrange
        authContext.UserId.Returns(17L);
        var notifications = new MockQuery<Notification>();
        context.Set<Notification>().Returns(notifications.Rows);
        notifications.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(7));
        using var cancellation = new CancellationTokenSource();

        // Act
        var result = await sut.CountUnseenAsync(cancellation.Token);

        // Assert
        Assert.Equal(7, result);
        await notifications.Provider.Received(1).ExecuteAsync<Task<int>>(Arg.Any<Expression>(), cancellation.Token);
    }

    [Theory]
    [InlineData(1, 0, false, true)]
    [InlineData(0, 0, false, false)]
    [InlineData(0, 1, false, true)]
    [InlineData(0, 1, true, true)]
    public async Task MarkAsSeenAsync_OnChangedOrAlreadySeenCount_MapsAvailabilityAndDeduplicates(int changed, int seen, bool duplicate, bool accepted)
    {
        // Arrange
        authContext.UserId.Returns(17L);
        clock.GetUtcNow().Returns(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var notifications = new MockQuery<Notification>();
        context.Set<Notification>().Returns(notifications.Rows);
        notifications.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(changed), Task.FromResult(seen));
        var id = 152L;
        var request = new MarkNotificationsAsSeenRequest { NotificationIds = duplicate ? [id, id] : [id] };

        // Act
        var error = await Record.ExceptionAsync(() => sut.MarkAsSeenAsync(request));

        // Assert
        if (accepted)
            Assert.Null(error);
        else
            Assert.IsType<NotFoundException>(error);
        await notifications.Provider.Received(changed > 0 ? 1 : 2).ExecuteAsync<Task<int>>(Arg.Any<Expression>(), CancellationToken.None);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteExpiredAsync_OnBulkDependencyCompletion_ForwardsCancellation()
    {
        // Arrange
        clock.GetUtcNow().Returns(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var notifications = new MockQuery<Notification>();
        context.Set<Notification>().Returns(notifications.Rows);
        notifications.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(4));
        using var cancellation = new CancellationTokenSource();

        // Act
        await sut.DeleteExpiredAsync(cancellation.Token);

        // Assert
        clock.Received(1).GetUtcNow();
        await notifications.Provider.Received(1).ExecuteAsync<Task<int>>(Arg.Any<Expression>(), cancellation.Token);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static CreateNotificationRequest Request() => new()
    {
        RecipientId = 17L,
        Title = "Title",
        Description = "Description",
        Kind = NotificationKind.NewFollower,
        Context = new NotificationContext { ActorUserId = 11L },
    };
}
