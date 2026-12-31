using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NSubstitute;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Review;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class ReviewServiceTests
{
    private readonly AppDbContext context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly ReviewService sut;

    public ReviewServiceTests() => sut = new ReviewService(context, authContext);

    public static TheoryData<int, string?> InvalidFields => new()
    {
        { 0, "Low" },
        { 6, "High" },
        { 2, null },
        { 3, " \t" },
        { 4, "a\0b" },
        { 5, new string('a', 2001) },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task CreateAsync_OnInvalidFields_RejectsBeforeStorage(int rating, string? text)
    {
        // Arrange
        var request = new CreateReviewRequest { GameId = 110L, Rating = rating, Text = text! };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
    }

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task UpdateAsync_OnInvalidFields_RejectsBeforeStorage(int rating, string? text)
    {
        // Arrange
        var request = new UpdateReviewRequest { Rating = rating, Text = text! };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UpdateAsync(0L, request));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAsync_OnParentLookup_MapsNotFoundOrAddsGeneratedReview(bool found)
    {
        // Arrange
        authContext.UserId.Returns(14L);
        var parent = new Game { Id = 111L, Name = "Game" };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(found ? parent : null));
        if (found)
            MockEntry.For<Game, DateTime?>(context, parent);
        var reviews = new MockQuery<Review>();
        context.Set<Review>().Returns(reviews.Rows);
        Review? added = null;
        reviews.Rows.When(set => set.Add(Arg.Any<Review>())).Do(call => added = call.Arg<Review>());
        var request = new CreateReviewRequest { GameId = parent.Id, Rating = 4, Text = "Exact review" };

        // Act & Assert
        if (!found)
        {
            await Assert.ThrowsAsync<NotFoundException>(() => sut.CreateAsync(request));
            Assert.Null(added);
            return;
        }
        var result = await sut.CreateAsync(request);
        Assert.NotNull(added);
        Assert.Equal(0L, added.Id);
        Assert.Equal((parent.Id, 14L, request.Rating, request.Text), (added.GameId, added.AuthorId, added.Rating, added.Text));
        Assert.Equal(0, added.CreatedAt.Ticks % TimeSpan.TicksPerMicrosecond);
        Assert.Equal((added.Id, added.AuthorId, added.CreatedAt), (result.Id, result.AuthorId, result.CreatedAt));
        await context.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_OnMissingOrForeignReview_MapsDependencyResultToDenial(bool found)
    {
        // Arrange
        authContext.UserId.Returns(14L);
        var reviews = new MockQuery<Review>();
        context.Set<Review>().Returns(reviews.Rows);
        var review = found ? new Review { Id = 112L, AuthorId = 13L } : null;
        reviews.Provider.ExecuteAsync<Task<Review?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(review));

        // Act
        var error = await Record.ExceptionAsync(() => sut.UpdateAsync(113L, new UpdateReviewRequest { Rating = 3, Text = "Updated" }));

        // Assert
        Assert.IsType(found ? typeof(AuthorizationException) : typeof(NotFoundException), error);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_OnOwnedReview_ChangesOnlyEditableFieldsAfterParentCheck(bool parentFound)
    {
        // Arrange
        authContext.UserId.Returns(14L);
        var review = new Review { Id = 114L, AuthorId = 14L, GameId = 115L, Rating = 1, Text = "Original", CreatedAt = DateTime.UnixEpoch };
        var reviews = new MockQuery<Review>();
        context.Set<Review>().Returns(reviews.Rows);
        reviews.Provider.ExecuteAsync<Task<Review?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Review?>(review));
        var parent = new Game { Id = review.GameId };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(parentFound ? parent : null));
        MockEntry.For<Game, DateTime?>(context, parent);
        var entry = MockEntry.For<Review, int>(context, review);
        entry.Property(Arg.Any<Expression<Func<Review, string>>>()).Returns(Substitute.For<PropertyEntry<Review, string>>(new object?[] { null, null }));
        var request = new UpdateReviewRequest { Rating = 5, Text = "Changed" };

        // Act & Assert
        if (!parentFound)
        {
            await Assert.ThrowsAsync<NotFoundException>(() => sut.UpdateAsync(review.Id, request));
            Assert.Equal((1, "Original"), (review.Rating, review.Text));
            return;
        }
        var result = await sut.UpdateAsync(review.Id, request);
        Assert.Equal((request.Rating, request.Text), (review.Rating, review.Text));
        Assert.Equal((review.Id, 14L, DateTime.UnixEpoch), (result.Id, result.AuthorId, result.CreatedAt));
        await context.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task DeleteAsync_OnAuthorOrStaff_RemovesOnlyWhenPermitted(bool owner, bool staff)
    {
        // Arrange
        authContext.UserId.Returns(11L);
        authContext.IsAuthorizedAsync("RequireModerator").Returns(staff);
        var review = new Review { Id = 116L, AuthorId = owner ? 11L : 13L, GameId = 117L };
        var reviews = new MockQuery<Review>();
        context.Set<Review>().Returns(reviews.Rows);
        reviews.Provider.ExecuteAsync<Task<Review?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Review?>(review));
        var parent = new Game { Id = review.GameId };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Game?>(parent));
        MockEntry.For<Game, DateTime?>(context, parent);

        // Act & Assert
        if (!owner && !staff)
            await Assert.ThrowsAsync<AuthorizationException>(() => sut.DeleteAsync(review.Id));
        else
            await sut.DeleteAsync(review.Id);
        reviews.Rows.Received(owner || staff ? 1 : 0).Remove(review);
        await context.Received(owner || staff ? 1 : 0).SaveChangesAsync(Arg.Any<CancellationToken>());
        await authContext.Received(owner ? 0 : 1).IsAuthorizedAsync("RequireModerator");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueryAsync_OnSelectedDependencyRows_MapsCountAndEveryReview(bool populated)
    {
        // Arrange
        ReviewListItemResponse[] items = populated
            ? [new() { Id = 118L, AuthorId = 14L, Rating = 2, Text = "First" },
                new() { Id = 119L, AuthorId = 14L, Rating = 5, Text = "Second" }] : [];
        var reviews = new MockQuery<Review>();
        var selected = new MockQuery<ReviewListItemResponse>(items);
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        context.Set<Review>().Returns(reviews.Rows);
        reviews.Provider.CreateQuery<ReviewListItemResponse>(Arg.Any<Expression>()).Returns(selected.Rows);
        reviews.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(populated ? 7 : 0));
        var request = new ReviewQueryRequest { Page = 2, PageSize = 3, GameId = populated ? 120L : null, AuthorId = populated ? 14L : null };

        // Act
        var result = await sut.QueryAsync(request);

        // Assert
        Assert.Equal(populated ? 7 : 0, result.TotalCount);
        Assert.Equal((2, 3), (result.Page, result.PageSize));
        Assert.Equal(items.Select(item => (item.Id, item.Rating, item.Text)), result.Items.Select(item => (item.Id, item.Rating, item.Text)));
    }

    [Fact]
    public async Task CreateAsync_OnMissingGameId_RejectsBeforeIdentityOrStorage()
    {
        // Arrange
        var request = new CreateReviewRequest { Rating = 3, Text = "Review" };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
        Assert.Empty(authContext.ReceivedCalls());
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task Write_OnMissingAuthor_RejectsBeforeLookup(string operation)
    {
        // Arrange
        authContext.UserId.Returns((long?)null);
        Func<Task> action = operation switch
        {
            "create" => () => sut.CreateAsync(new CreateReviewRequest { GameId = 121L, Rating = 3, Text = "Review" }),
            "update" => () => sut.UpdateAsync(122L, new UpdateReviewRequest { Rating = 3, Text = "Review" }),
            _ => () => sut.DeleteAsync(123L),
        };

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(action);
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(0, 20, SortDirection.Asc, null)]
    [InlineData(1, 101, SortDirection.Asc, null)]
    [InlineData(1, 20, (SortDirection)99, null)]
    [InlineData(1, 20, SortDirection.Asc, -1L)]
    public async Task QueryAsync_OnInvalidInput_RejectsBeforeStorage(int page, int size, SortDirection direction, long? authorId)
    {
        // Arrange
        var request = new ReviewQueryRequest { Page = page, PageSize = size, SortDirection = direction, AuthorId = authorId };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));
        Assert.Empty(context.ReceivedCalls());
    }
}
