using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using NodaTime;
using Npgsql;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Models.Users;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class UsersServiceTests
{
    private readonly UserManager<User> userManager = Substitute.For<UserManager<User>>(
        Substitute.For<IUserStore<User>>(), null, null, null, null, null, null, null, null);
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly AppDbContext context = MockDbContext.Create();
    private readonly IStoredFileService files = Substitute.For<IStoredFileService>();
    private readonly INotificationsService notifications = Substitute.For<INotificationsService>();
    private UsersService sut;

    public UsersServiceTests()
    {
        sut = new UsersService(context, userManager, authContext,
            files, notifications,
            Substitute.For<ILogger<UsersService>>(), TimeProvider.System, DateTimeZone.Utc);
    }

    public static TheoryData<string?, string?> InvalidFilters => new()
    {
        { "name\0", null },
        { new string('s', 257), null },
        { null, "Role\0" },
        { null, new string('r', 257) }
    };

    [Fact]
    public async Task QueryAsync_OnUnauthorizedCaller_RejectsBeforeValidationOrStorage()
    {
        // Arrange
        var request = new UserQueryRequest { Search = new string('x', 257) };
        authContext.IsAuthorizedAsync("RequireUser").Returns(false);

        // Act & Assert
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryAsync(request));
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task QueryAsync_OnProtectedSort_RejectsBeforeValidation()
    {
        // Arrange
        var request = new UserQueryRequest { SortBy = "eMaIl", Search = new string('x', 257) };
        authContext.IsAuthorizedAsync("RequireUser").Returns(true);

        // Act & Assert
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryAsync(request));
    }

    [Fact]
    public async Task QueryAsync_OnRolesSort_RejectsBeforeValidation()
    {
        // Arrange
        var request = new UserQueryRequest { SortBy = "roles" };
        authContext.IsAuthorizedAsync("RequireUser").Returns(true);

        // Act & Assert
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryAsync(request));
    }

    [Fact]
    public async Task QueryStaffAsync_OnUnauthorizedCaller_RejectsBeforeValidationOrStorage()
    {
        // Arrange
        var request = new StaffUserQueryRequest { Search = new string('x', 257) };
        authContext.IsAuthorizedAsync("RequireModerator").Returns(false);

        // Act & Assert
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryStaffAsync(request));
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Theory]
    [MemberData(nameof(InvalidFilters))]
    public async Task QueryAsync_OnInvalidFilter_RejectsBeforeStorage(string? search, string? role)
    {
        // Arrange
        var request = new StaffUserQueryRequest { Search = search, Role = role };
        authContext.IsAuthorizedAsync("RequireModerator").Returns(true);

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryStaffAsync(request));
    }

    [Fact]
    public async Task QueryAsync_OnInvalidSortDirection_RejectsBeforeStorage()
    {
        // Arrange
        var request = new UserQueryRequest { SortDirection = (SortDirection)42 };
        authContext.IsAuthorizedAsync("RequireUser").Returns(true);

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("target\0")]
    public async Task DeleteAsync_OnInvalidIdentifier_RejectsBeforeIdentity(string? id)
    {
        // Act
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.DeleteAsync(id!));

        // Assert
        Assert.Empty(authContext.ReceivedCalls());
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task DeleteAsync_OnSelfDelete_RejectsBeforeLookup()
    {
        // Arrange
        authContext.UserId.Returns("actor");

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.DeleteAsync("actor"));

        // Assert
        Assert.Equal(StringConstants.CannotDeleteSelf, error.Message);
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Fact]
    public async Task DeleteAsync_OnUnknownTarget_ReturnsNotFound()
    {
        // Arrange
        authContext.UserId.Returns("actor");
        userManager.FindByIdAsync("target").Returns((User?)null);

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.DeleteAsync("target"));
    }

    [Fact]
    public async Task DeleteAsync_OnDeletedAccount_ReturnsConflict()
    {
        // Arrange
        authContext.UserId.Returns("actor");
        userManager.FindByIdAsync("target").Returns(new User { Id = "target", DeletedAt = DateTime.UnixEpoch });

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.DeleteAsync("target"));

        // Assert
        Assert.Equal(StringConstants.UserAlreadyDeleted, error.Message);
    }

    [Theory]
    [InlineData("none")]
    [InlineData("following")]
    [InlineData("followers")]
    [InlineData("both")]
    public async Task QueryAsync_OnOptionalFollowInputs_MapsSelectedDirectoryProjection(string mode)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(true);
        authContext.UserId.Returns("actor");
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(4));
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        var follows = new MockQuery<UserFollow>();
        context.Set<UserFollow>().Returns(follows.Rows);
        var pictureId = Guid.NewGuid();
        var selected = new MockQuery<UserDirectoryProjection>(new UserDirectoryProjection { Id = "selected", UserName = "Selected", ProfilePictureId = pictureId });
        users.Provider.CreateQuery<UserDirectoryProjection>(Arg.Any<Expression>()).Returns(selected.Rows);
        var request = new UserQueryRequest { Page = 2, PageSize = 3, Id = mode == "none" ? null : "selected", Search = mode == "none" ? null : "selected", Following = mode is "following" or "both" ? true : null, Followers = mode is "followers" or "both" ? false : null };

        // Act
        var result = await sut.QueryAsync(request);

        // Assert
        Assert.Equal((2, 3, 4), (result.Page, result.PageSize, result.TotalCount));
        var item = Assert.Single(result.Items);
        Assert.Equal(("selected", "Selected", pictureId), (item.Id, item.UserName, item.ProfilePictureId));
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("banned")]
    [InlineData("not-banned")]
    [InlineData("enriched")]
    [InlineData("deleted")]
    [InlineData("deleted-name")]
    public async Task QueryStaffAsync_OnSelectedPage_MapsBanStatePrivacyAndOwnedLinks(string mode)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireModerator).Returns(true);
        var deleted = mode is "deleted" or "deleted-name";
        var user = new User { Id = "selected", UserName = "Selected", Email = "selected@example.test", DeletedAt = deleted ? DateTime.UnixEpoch : null };
        var users = new MockQuery<User>(mode == "empty" ? [] : [user]);
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(mode == "empty" ? 0 : 7));
        var links = new MockQuery<UserProfileLink>(new UserProfileLink { UserId = user.Id, Label = "Second", Url = "https://second.test", Position = 1 }, new UserProfileLink { UserId = "other", Label = "Other", Url = "https://other.test" }, new UserProfileLink { UserId = user.Id, Label = "First", Url = "https://first.test", Position = 0 });
        context.Set<UserProfileLink>().Returns(links.Rows);
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        var bannedIds = new MockQuery<string>(user.Id);
        bans.Provider.CreateQuery<string>(Arg.Any<Expression>()).Returns(bannedIds.Rows);
        var request = new StaffUserQueryRequest { Page = 2, PageSize = 3, IsDeleted = deleted, SortBy = mode == "deleted" ? "Email" : null, IsBanned = mode switch { "banned" => true, "not-banned" => false, _ => null }, Search = "selected", Role = deleted ? null : "User", Id = user.Id };

        // Act
        var result = await sut.QueryStaffAsync(request);

        // Assert
        Assert.Equal((2, 3, mode == "empty" ? 0 : 7), (result.Page, result.PageSize, result.TotalCount));
        if (mode == "empty")
            Assert.Empty(result.Items);
        else
        {
            var item = Assert.Single(result.Items);
            Assert.Equal(user.Id, item.Id);
            Assert.Equal(mode != "not-banned", item.IsBanned);
            if (deleted)
            {
                Assert.True(item.IsDeleted);
                Assert.Null(item.Email);
                Assert.Null(item.Roles);
                Assert.Null(item.Links);
            }
            else
            {
                Assert.Equal(user.Email, item.Email);
                string[] expectedLabels = ["First", "Second"];
                Assert.Equal(expectedLabels, item.Links!.Select(link => link.Label));
            }
        }
    }

    [Theory]
    [InlineData("missing-actor")]
    [InlineData("deleted-actor")]
    [InlineData("banned-actor")]
    [InlineData("admin-lost")]
    [InlineData("missing-target")]
    public async Task ReplaceProfileLinksAsync_OnLoadedAccessFailure_DoesNotCommit(string outcome)
    {
        // Arrange
        var setup = ConfigureAccount();
        authContext.IsAuthorizedAsync(AppPolicies.RequireAdmin).Returns(true);
        User? actor = new User { Id = "actor", DeletedAt = outcome == "deleted-actor" ? DateTime.UnixEpoch : null, UserRoles = outcome == "admin-lost" ? [] : [new() { Role = new IdentityRole("Admin") }] };
        if (outcome == "missing-actor")
            actor = null;
        var target = outcome == "missing-target" ? null : new User { Id = "target" };
        setup.Users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(actor), Task.FromResult(target));
        setup.Bans.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(outcome == "banned-actor"));

        // Act
        var error = await Record.ExceptionAsync(() => sut.ReplaceProfileLinksAsync("target", new ReplaceUserProfileLinksRequest()));

        // Assert
        Assert.IsType(outcome == "missing-target" ? typeof(NotFoundException) : typeof(AuthorizationException), error);
        await setup.Transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 0)]
    [InlineData(2, 1)]
    [InlineData(2, 3)]
    public async Task ReplaceProfileLinksAsync_OnReplacementAndRetry_RebuildsOrderedChildrenOrReturnsConflict(int count, int failures)
    {
        // Arrange
        var setup = ConfigureAccount();
        authContext.IsAuthorizedAsync(AppPolicies.RequireAdmin).Returns(true);
        var other = count == 2 && failures == 0;
        setup.Actor.UserRoles = [new() { Role = new IdentityRole(other ? "Admin" : "User") }];
        var target = other ? new User { Id = "target" } : setup.Actor;
        var lookups = 0;
        setup.Users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<User?>(++lookups % 2 == 1 ? setup.Actor : target));
        var old = new UserProfileLink { Id = Guid.NewGuid(), UserId = target.Id, Label = "Old", Url = "https://old.test" };
        var links = new MockQuery<UserProfileLink>(old);
        context.Set<UserProfileLink>().Returns(links.Rows);
        var selected = new MockQuery<UserProfileLinkResponse>();
        links.Provider.CreateQuery<UserProfileLinkResponse>(Arg.Any<Expression>()).Returns(selected.Rows);
        var added = new List<UserProfileLink>();
        links.Rows.When(set => set.Add(Arg.Any<UserProfileLink>())).Do(call => added.Add(call.Arg<UserProfileLink>()));
        var saves = 0;
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => ++saves <= failures ? Task.FromException<int>(new DbUpdateConcurrencyException()) : Task.FromResult(1));
        var request = new ReplaceUserProfileLinksRequest { Links = count == 0 ? null : [new() { Label = "First", Url = "https://first.test" }, new() { Label = "Second", Url = "https://second.test" }] };

        // Act
        var error = await Record.ExceptionAsync(() => sut.ReplaceProfileLinksAsync(target.Id, request));

        // Assert
        if (failures == 3)
            Assert.IsType<ConflictException>(error);
        else
        {
            Assert.Null(error);
            Assert.Equal(count, added.Count);
            Assert.Equal(Enumerable.Range(0, count).Select(position => (long)position), added.Select(link => link.Position));
            Assert.All(added, link => { Assert.NotEqual(Guid.Empty, link.Id); Assert.Equal(target.Id, link.UserId); });
            Assert.Equal((request.Links ?? []).Select(link => link!.Label), added.Select(link => link.Label));
        }
        await setup.Transaction.Received(failures == 3 ? 0 : 1).CommitAsync(Arg.Any<CancellationToken>());
        await setup.Transaction.Received(Math.Min(failures, 2)).RollbackAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("absent")]
    [InlineData("parent-missing")]
    [InlineData("retry")]
    [InlineData("exhausted")]
    public async Task FavoriteWrite_OnDependencyResults_ChangesOwnedSelectionOrMapsFailure(string outcome)
    {
        // Arrange
        var setup = ConfigureAccount();
        var game = new Game { Id = Guid.NewGuid() };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(outcome == "parent-missing" ? null : game));
        MockEntry.For<Game, DateTime?>(context, game);
        var favorites = new MockQuery<UserFavoriteGame>();
        context.Set<UserFavoriteGame>().Returns(favorites.Rows);
        var selected = outcome == "absent" ? null : new UserFavoriteGame { UserId = setup.Actor.Id, GameId = game.Id };
        favorites.Provider.ExecuteAsync<Task<UserFavoriteGame?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(selected));
        var failures = outcome switch { "retry" => 1, "exhausted" => 3, _ => 0 };
        var saves = 0;
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => ++saves <= failures ? Task.FromException<int>(new DbUpdateConcurrencyException()) : Task.FromResult(1));
        var add = outcome is not ("remove" or "absent");
        Func<Task> action = add ? () => sut.AddFavoriteGameAsync(new AddUserFavoriteGameRequest { GameId = game.Id }) : () => sut.RemoveFavoriteGameAsync(game.Id);

        // Act
        var error = await Record.ExceptionAsync(action);

        // Assert
        var success = outcome is "add" or "remove" or "retry";
        if (success)
            Assert.Null(error);
        else
            Assert.IsType(outcome == "exhausted" ? typeof(ConflictException) : typeof(NotFoundException), error);
        favorites.Rows.Received(success && add ? 1 : 0).Add(Arg.Is<UserFavoriteGame>(favorite => favorite.UserId == setup.Actor.Id && favorite.GameId == game.Id));
        favorites.Rows.Received(outcome == "remove" ? 1 : 0).Remove(Arg.Any<UserFavoriteGame>());
        await setup.Transaction.Received(success ? 1 : 0).CommitAsync(Arg.Any<CancellationToken>());
        await setup.Transaction.Received(failures).RollbackAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("add")]
    [InlineData("reverse-order")]
    [InlineData("duplicate")]
    [InlineData("target-missing")]
    [InlineData("remove")]
    [InlineData("remove-absent")]
    [InlineData("retry")]
    [InlineData("exhausted")]
    public async Task FollowWrite_OnDependencyResults_OrdersAccountWritesAndCommitsNotificationWithPair(string outcome)
    {
        // Arrange
        var setup = ConfigureAccount();
        var actor = setup.Actor;
        actor.Id = outcome == "reverse-order" ? "z-actor" : "actor";
        authContext.UserId.Returns(actor.Id);
        var target = new User { Id = outcome == "reverse-order" ? "a-target" : "z-target", ConcurrencyStamp = "target-version" };
        actor.ConcurrencyStamp = "actor-version";
        var add = outcome is not ("remove" or "remove-absent");
        var lookups = 0;
        setup.Users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (!add || ++lookups % 2 == 1)
                return Task.FromResult<User?>(actor);
            return Task.FromResult(outcome == "target-missing" ? null : target);
        });
        var follows = new MockQuery<UserFollow>();
        context.Set<UserFollow>().Returns(follows.Rows);
        follows.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(outcome == "duplicate"));
        follows.Provider.ExecuteAsync<Task<UserFollow?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(outcome == "remove-absent" ? null : new UserFollow { FollowerId = actor.Id, FollowedId = target.Id }));
        var failures = outcome switch { "retry" => 1, "exhausted" => 3, _ => 0 };
        var saves = 0;
        var order = new List<string>();
        var actorVersion = actor.ConcurrencyStamp;
        var targetVersion = target.ConcurrencyStamp;
        context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            if (actorVersion != actor.ConcurrencyStamp) { order.Add(actor.Id); actorVersion = actor.ConcurrencyStamp; }
            if (targetVersion != target.ConcurrencyStamp) { order.Add(target.Id); targetVersion = target.ConcurrencyStamp; }
            return ++saves <= failures ? Task.FromException<int>(new DbUpdateConcurrencyException()) : Task.FromResult(1);
        });
        Func<Task> action = add ? () => sut.FollowAsync(new FollowUserRequest { UserId = target.Id }) : () => sut.UnfollowAsync(target.Id);

        // Act
        var error = await Record.ExceptionAsync(action);

        // Assert
        var success = outcome is "add" or "reverse-order" or "remove" or "retry";
        if (success)
            Assert.Null(error);
        else
            Assert.IsType(outcome is "duplicate" or "exhausted" ? typeof(ConflictException) : typeof(NotFoundException), error);
        if (outcome is "add" or "reverse-order")
            Assert.Equal(outcome == "reverse-order" ? target.Id : actor.Id, order[0]);
        await notifications.Received(success && add ? 1 : 0).CreateAsync(Arg.Is<CreateNotificationRequest>(request => request.RecipientId == target.Id && request.Context.ActorUserId == actor.Id && request.Kind == NotificationKind.NewFollower), setup.Transaction, Arg.Any<CancellationToken>());
        follows.Rows.Received(success && add ? 1 : 0).Add(Arg.Is<UserFollow>(follow => follow.FollowerId == actor.Id && follow.FollowedId == target.Id));
        follows.Rows.Received(outcome == "remove" ? 1 : 0).Remove(Arg.Any<UserFollow>());
        await setup.Transaction.Received(success ? 1 : 0).CommitAsync(Arg.Any<CancellationToken>());
        await setup.Transaction.Received(failures).RollbackAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SetProfilePictureAsync_OnExistingOrEmptySlot_PublishesNewIdentityAndRetiresOnlyOldPicture(bool replace)
    {
        // Arrange
        var setup = ConfigureAccount();
        var old = new StoredFile { Id = Guid.NewGuid(), BlobKey = Guid.NewGuid(), Kind = StoredFileKind.Picture };
        setup.Actor.ProfilePictureId = replace ? old.Id : null;
        var stored = new MockQuery<StoredFile>();
        context.Set<StoredFile>().Returns(stored.Rows);
        stored.Provider.ExecuteAsync<Task<StoredFile>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(old));
        var staged = new StoredFileContent { BlobKey = Guid.NewGuid(), FileName = "picture.png", MediaType = "image/png", Size = 42 };
        files.StageAsync(Arg.Any<StoredFileKind>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(staged);
        StoredFile? added = null;
        stored.Rows.When(set => set.Add(Arg.Any<StoredFile>())).Do(call => added = call.Arg<StoredFile>());
        var committed = false;
        setup.Transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(_ => { committed = true; return Task.CompletedTask; });
        files.When(service => service.CleanUpBlob(old.BlobKey, old.Id)).Do(_ => Assert.True(committed));
        using var content = new MemoryStream();

        // Act
        var result = await sut.SetProfilePictureAsync("picture.png", "image/png", content);

        // Assert
        Assert.NotNull(added);
        Assert.Equal(added.Id, setup.Actor.ProfilePictureId);
        Assert.Equal(added.Id, result.Picture.Id);
        Assert.Equal(!replace, result.Created);
        Assert.Equal((staged.BlobKey, setup.Actor.Id), (added.BlobKey, added.UploaderId));
        stored.Rows.Received(replace ? 1 : 0).Remove(old);
        files.Received(replace ? 1 : 0).CleanUpBlob(old.BlobKey, old.Id);
        await setup.Transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("begin")]
    [InlineData("save")]
    [InlineData("serialization")]
    [InlineData("commit")]
    public async Task SetProfilePictureAsync_OnDependencyFailure_MapsSerializationAndRetainsUnconfirmedBlob(string phase)
    {
        // Arrange
        var setup = ConfigureAccount();
        var stored = new MockQuery<StoredFile>();
        context.Set<StoredFile>().Returns(stored.Rows);
        var staged = new StoredFileContent { BlobKey = Guid.NewGuid(), FileName = "picture.png", MediaType = "image/png", Size = 42 };
        files.StageAsync(Arg.Any<StoredFileKind>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(staged);
        Exception failure = phase == "serialization" ? new DbUpdateException("write", new PostgresException("serialization", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure)) : new IOException("selected-failure");
        if (phase == "begin")
            context.Database.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<IDbContextTransaction>(failure));
        else if (phase == "commit")
            setup.Transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(failure));
        else
            context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<int>(failure));
        using var content = new MemoryStream();

        // Act
        var error = await Record.ExceptionAsync(() => sut.SetProfilePictureAsync("picture.png", "image/png", content));

        // Assert
        if (phase == "serialization")
            Assert.IsType<ConflictException>(error);
        else
            Assert.Same(failure, error);
        files.Received(phase == "commit" ? 0 : 1).CleanUpBlob(staged.BlobKey, null);
        await setup.Transaction.Received(phase == "begin" ? 0 : 1).DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemoveProfilePictureAsync_OnSlotLookup_MapsMissingOrRetiresPicture(bool present)
    {
        // Arrange
        var setup = ConfigureAccount();
        var file = new StoredFile { Id = Guid.NewGuid(), BlobKey = Guid.NewGuid() };
        setup.Actor.ProfilePictureId = present ? file.Id : null;
        var stored = new MockQuery<StoredFile>();
        context.Set<StoredFile>().Returns(stored.Rows);
        stored.Provider.ExecuteAsync<Task<StoredFile>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(file));

        // Act
        var error = await Record.ExceptionAsync(() => sut.RemoveProfilePictureAsync());

        // Assert
        if (present)
        {
            Assert.Null(error);
            Assert.Null(setup.Actor.ProfilePictureId);
        }
        else
            Assert.IsType<NotFoundException>(error);
        stored.Rows.Received(present ? 1 : 0).Remove(file);
        files.Received(present ? 1 : 0).CleanUpBlob(file.BlobKey, file.Id);
        await setup.Transaction.Received(present ? 1 : 0).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveProfilePictureAsync_OnCommitFailure_DoesNotRemoveBlob()
    {
        // Arrange
        var setup = ConfigureAccount();
        var file = new StoredFile { Id = Guid.NewGuid(), BlobKey = Guid.NewGuid() };
        setup.Actor.ProfilePictureId = file.Id;
        var stored = new MockQuery<StoredFile>();
        context.Set<StoredFile>().Returns(stored.Rows);
        stored.Provider.ExecuteAsync<Task<StoredFile>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(file));
        var error = new IOException("commit-failure");
        setup.Transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(error));

        // Act
        var result = await Assert.ThrowsAsync<IOException>(() => sut.RemoveProfilePictureAsync());

        // Assert
        Assert.Same(error, result);
        files.DidNotReceive().CleanUpBlob(Arg.Any<Guid>(), Arg.Any<Guid?>());
        await setup.Transaction.Received(1).DisposeAsync();
    }

    [Fact]
    public async Task SetProfilePictureAsync_OnMissingOwner_CleansStagedBlobWithoutCommit()
    {
        // Arrange
        var setup = ConfigureAccount();
        setup.Users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<User?>(null));
        var staged = new StoredFileContent { BlobKey = Guid.NewGuid(), FileName = "picture.png", MediaType = "image/png", Size = 42 };
        files.StageAsync(Arg.Any<StoredFileKind>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(staged);
        using var content = new MemoryStream();

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.SetProfilePictureAsync("picture.png", "image/png", content));
        files.Received(1).CleanUpBlob(staged.BlobKey, null);
        await setup.Transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("empty", false)]
    [InlineData("ongoing", true)]
    [InlineData("ended", false)]
    public async Task DeleteAsync_OnSelectedResources_EndsParticipationAndCleansPictureAfterCommit(string state, bool picture)
    {
        // Arrange
        var setup = ConfigureAccount();
        var user = new User { Id = "target", PhoneNumber = "private", PhoneNumberConfirmed = true, TwoFactorEnabled = true };
        userManager.FindByIdAsync(user.Id).Returns(user);
        userManager.GetRolesAsync(user).Returns(new List<string>());
        userManager.RemovePasswordAsync(user).Returns(IdentityResult.Success);
        userManager.SetUserNameAsync(user, Arg.Any<string>()).Returns(IdentityResult.Success);
        userManager.SetEmailAsync(user, Arg.Any<string>()).Returns(IdentityResult.Success);
        userManager.SetLockoutEnabledAsync(user, true).Returns(IdentityResult.Success);
        userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue).Returns(IdentityResult.Success);
        userManager.UpdateAsync(user).Returns(IdentityResult.Success);
        var clock = Substitute.For<TimeProvider>();
        var now = new DateTimeOffset(2025, 1, 1, 23, 30, 0, TimeSpan.Zero);
        clock.GetUtcNow().Returns(now);
        var logger = Substitute.For<ILogger<UsersService>>();
        var debug = state == "ongoing";
        logger.IsEnabled(LogLevel.Debug).Returns(debug);
        sut = new UsersService(context, userManager, authContext, files, notifications, logger, clock, DateTimeZoneProviders.Tzdb["Asia/Tokyo"]);
        var profileLinks = new MockQuery<UserProfileLink>();
        var notificationRows = new MockQuery<Notification>();
        var followRows = new MockQuery<UserFollow>();
        var favoriteRows = new MockQuery<UserFavoriteGame>();
        context.Set<UserProfileLink>().Returns(profileLinks.Rows);
        context.Set<Notification>().Returns(notificationRows.Rows);
        context.Set<UserFollow>().Returns(followRows.Rows);
        context.Set<UserFavoriteGame>().Returns(favoriteRows.Rows);
        var token = new RefreshToken { UserId = user.Id, ExpiresAt = DateTime.UtcNow.AddDays(1) };
        var tokenRows = new MockQuery<RefreshToken>(token);
        context.Set<RefreshToken>().Returns(tokenRows.Rows);
        var file = new StoredFile { Id = Guid.NewGuid(), BlobKey = Guid.NewGuid() };
        user.ProfilePictureId = picture ? file.Id : null;
        var stored = new MockQuery<StoredFile>();
        context.Set<StoredFile>().Returns(stored.Rows);
        stored.Provider.ExecuteAsync<Task<StoredFile>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(file));
        var campaign = new Campaign
        {
            Id = Guid.NewGuid(),
            Status = state == "ended" ? CampaignStatus.Ended : CampaignStatus.Ongoing,
            Participants =
            {
                new CampaignParticipant
                {
                    UserId = user.Id,
                    Periods = { new CampaignParticipationPeriod { StartedByUserId = user.Id } },
                },
            },
            MasterAssignments = { new CampaignMasterAssignment { UserId = user.Id, StartedByUserId = user.Id } },
        };
        var campaignRows = new MockQuery<Campaign>(state == "empty" ? [] : [campaign]);
        context.Set<Campaign>().Returns(campaignRows.Rows);
        MockEntry.For<Campaign, CampaignStatus>(context, campaign);
        var completions = new MockQuery<CampaignCompletion>();
        context.Set<CampaignCompletion>().Returns(completions.Rows);
        CampaignCompletion? added = null;
        completions.Rows.When(set => set.Add(Arg.Any<CampaignCompletion>())).Do(call => added = call.Arg<CampaignCompletion>());
        var committed = false;
        setup.Transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(_ => { committed = true; return Task.CompletedTask; });
        files.When(service => service.CleanUpBlob(file.BlobKey, file.Id)).Do(_ => Assert.True(committed));

        // Act
        await sut.DeleteAsync(user.Id);

        // Assert
        Assert.Equal(now.UtcDateTime, user.DeletedAt);
        await profileLinks.Provider.Received(1).ExecuteAsync<Task<int>>(Arg.Is<Expression>(expression => expression is MethodCallExpression && ((MethodCallExpression)expression).Method.Name == nameof(EntityFrameworkQueryableExtensions.ExecuteDelete)), CancellationToken.None);
        await notificationRows.Provider.Received(1).ExecuteAsync<Task<int>>(Arg.Is<Expression>(expression => expression is MethodCallExpression && ((MethodCallExpression)expression).Method.Name == nameof(EntityFrameworkQueryableExtensions.ExecuteDelete)), CancellationToken.None);
        await followRows.Provider.Received(1).ExecuteAsync<Task<int>>(Arg.Is<Expression>(expression => expression is MethodCallExpression && ((MethodCallExpression)expression).Method.Name == nameof(EntityFrameworkQueryableExtensions.ExecuteDelete)), CancellationToken.None);
        await favoriteRows.Provider.Received(1).ExecuteAsync<Task<int>>(Arg.Is<Expression>(expression => expression is MethodCallExpression && ((MethodCallExpression)expression).Method.Name == nameof(EntityFrameworkQueryableExtensions.ExecuteDelete)), CancellationToken.None);
        Assert.Null(user.PhoneNumber);
        Assert.False(user.PhoneNumberConfirmed);
        Assert.False(user.TwoFactorEnabled);
        Assert.Equal(RevokeReason.SecurityRevocation, token.RevokeReason);
        if (state != "empty")
        {
            var period = Assert.Single(Assert.Single(campaign.Participants).Periods);
            Assert.Equal(new DateOnly(2025, 1, 2), period.EndedOn);
            Assert.Equal(now.UtcDateTime, period.EndedAt);
            Assert.Equal("actor", period.EndedByUserId);
            Assert.Equal(CampaignHistoryCause.AccountDeletion, period.EndCause);
            Assert.Equal("actor", Assert.Single(campaign.MasterAssignments).EndedByUserId);
            Assert.Equal(CampaignStatus.Ended, campaign.Status);
        }
        if (state == "ongoing")
        {
            Assert.NotNull(added);
            Assert.Equal((campaign.Id, "actor", new DateOnly(2025, 1, 2)), (added.CampaignId, added.ActorUserId, added.CompletedOn));
            Assert.Equal(CampaignStatus.Ongoing, added.PreviousStatus);
            Assert.Equal(CampaignHistoryCause.LastParticipantAccountDeletion, added.Cause);
        }
        else
            Assert.Null(added);
        files.Received(picture ? 1 : 0).CleanUpBlob(file.BlobKey, file.Id);
        await setup.Transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        var logs = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).ToArray();
        if (debug)
        {
            Assert.Collection(logs,
                call => Assert.Equal("Deleting user {UserId}", Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(call.GetArguments()[2]).ToDictionary()["{OriginalFormat}"]),
                call => Assert.Equal("Deleted user {UserId}", Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(call.GetArguments()[2]).ToDictionary()["{OriginalFormat}"]));
            Assert.All(logs, call =>
            {
                var arguments = call.GetArguments();
                Assert.Equal(LogLevel.Debug, arguments[0]);
                Assert.Equal(user.Id, Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]).ToDictionary()["UserId"]);
            });
        }
        else
            Assert.Empty(logs);
    }

    private (User Actor, MockQuery<User> Users, MockQuery<UserBan> Bans, IDbContextTransaction Transaction) ConfigureAccount()
    {
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(true);
        authContext.UserId.Returns("actor");
        authContext.SecurityStamp.Returns("stamp");
        var actor = new User { Id = "actor", SecurityStamp = "stamp", UserRoles = [new() { Role = new IdentityRole("User") }] };
        var users = new MockQuery<User>();
        context.Users.Returns(users.Rows);
        users.Provider.ExecuteAsync<Task<User?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<User?>(actor));
        var bans = new MockQuery<UserBan>();
        context.Set<UserBan>().Returns(bans.Rows);
        bans.Provider.ExecuteAsync<Task<bool>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(false));
        return (actor, users, bans, MockDbContext.Transaction(context));
    }

    [Theory]
    [InlineData("Role")]
    [InlineData("IsBanned")]
    [InlineData("IsDeleted")]
    public async Task QueryAsync_OnOtherProtectedSorts_RejectsBeforeValidationOrStorage(string field)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(true);
        var request = new UserQueryRequest { SortBy = field, Search = new string('x', 257) };

        // Act & Assert
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryAsync(request));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "id\0")]
    public async Task Query_OnInvalidSelectedId_RejectsBeforeStorage(bool staff, string id)
    {
        // Arrange
        authContext.IsAuthorizedAsync(Arg.Any<string>()).Returns(true);
        Func<Task> action = staff
            ? () => sut.QueryStaffAsync(new StaffUserQueryRequest { Id = id })
            : () => sut.QueryAsync(new UserQueryRequest { Id = id });

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(action);
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("role")]
    [InlineData("identifier")]
    [InlineData("identity")]
    public async Task GetProfileAsync_OnInvalidAccessOrIdentifier_RejectsBeforeLookup(string category)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(category != "role");
        authContext.UserId.Returns(category == "identity" ? null : "actor");
        var id = category == "identifier" ? "" : "target";

        // Act
        var error = await Record.ExceptionAsync(() => sut.GetProfileAsync(id));

        // Assert
        Assert.IsType(category switch
        {
            "role" => typeof(AuthorizationException),
            "identifier" => typeof(BusinessValidationException),
            _ => typeof(AuthenticationException),
        }, error);
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("role")]
    [InlineData("identifier")]
    [InlineData("request")]
    [InlineData("other-account")]
    public async Task ReplaceProfileLinksAsync_OnRejectedAccessOrInput_DoesNotStartWrite(string category)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(category != "role");
        authContext.UserId.Returns("actor");
        var id = category switch { "identifier" => "", "other-account" => "target", _ => "actor" };
        var request = new ReplaceUserProfileLinksRequest { Links = category == "request" ? [null] : [] };

        // Act
        var error = await Record.ExceptionAsync(() => sut.ReplaceProfileLinksAsync(id, request));

        // Assert
        Assert.IsType(category is "identifier" or "request" ? typeof(BusinessValidationException) : typeof(AuthorizationException), error);
        if (category == "other-account")
            await authContext.Received(1).IsAuthorizedAsync(AppPolicies.RequireAdmin);
        Assert.Empty(context.ReceivedCalls());
    }

    [Fact]
    public async Task AddFavoriteGameAsync_OnMissingGame_RejectsBeforeAuthorization()
    {
        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.AddFavoriteGameAsync(new AddUserFavoriteGameRequest()));
        Assert.Empty(authContext.ReceivedCalls());
    }

    [Theory]
    [InlineData("role")]
    [InlineData("identity")]
    [InlineData("stamp")]
    public async Task AddFavoriteGameAsync_OnMissingPermissionOrCredentials_DoesNotStartWrite(string category)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(category != "role");
        authContext.UserId.Returns(category == "identity" ? null : "actor");
        authContext.SecurityStamp.Returns(category == "stamp" ? null : "stamp");

        // Act
        var error = await Record.ExceptionAsync(() => sut.AddFavoriteGameAsync(new AddUserFavoriteGameRequest { GameId = Guid.NewGuid() }));

        // Assert
        Assert.IsType(category == "role" ? typeof(AuthorizationException) : typeof(AuthenticationException), error);
        Assert.Empty(context.ReceivedCalls());
    }

    [Fact]
    public async Task RemoveFavoriteGameAsync_OnDeniedCaller_UsesSharedPermissionGate()
    {
        // Act & Assert
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.RemoveFavoriteGameAsync(Guid.NewGuid()));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("role")]
    [InlineData("identity")]
    [InlineData("stamp")]
    [InlineData("self")]
    public async Task FollowAsync_OnRejectedAccessOrSelfFollow_DoesNotStartWrite(string category)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(category != "role");
        authContext.UserId.Returns(category == "identity" ? null : "actor");
        authContext.SecurityStamp.Returns(category is "stamp" or "self" ? null : "stamp");
        var request = new FollowUserRequest { UserId = category == "self" ? "actor" : "target" };

        // Act
        var error = await Record.ExceptionAsync(() => sut.FollowAsync(request));

        // Assert
        Assert.IsType(category switch
        {
            "role" => typeof(AuthorizationException),
            "self" => typeof(BusinessValidationException),
            _ => typeof(AuthenticationException),
        }, error);
        Assert.Empty(context.ReceivedCalls());
    }

    [Fact]
    public async Task UnfollowAsync_OnSelfAndMissingStamp_DoesNotApplyTheFollowSelfGuard()
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireUser).Returns(true);
        authContext.UserId.Returns("actor");
        authContext.SecurityStamp.Returns((string?)null);

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(() => sut.UnfollowAsync("actor"));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FollowOrUnfollow_OnInvalidTarget_RejectsBeforeAuthorization(bool remove)
    {
        // Arrange
        Func<Task> action = remove
            ? () => sut.UnfollowAsync("target\0")
            : () => sut.FollowAsync(new FollowUserRequest { UserId = "target\0" });

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(action);
        Assert.Empty(authContext.ReceivedCalls());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProfilePicture_OnMissingIdentity_RejectsBeforeFileOrDatabaseAccess(bool remove)
    {
        // Arrange
        authContext.UserId.Returns((string?)null);
        using var content = new MemoryStream();
        Func<Task> action = remove
            ? () => sut.RemoveProfilePictureAsync()
            : () => sut.SetProfilePictureAsync("picture.png", "image/png", content);

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(action);
        Assert.Empty(files.ReceivedCalls());
        Assert.Empty(context.ReceivedCalls());
    }

    [Fact]
    public async Task SetProfilePictureAsync_OnStagingFailure_DoesNotStartDatabaseWrite()
    {
        // Arrange
        authContext.UserId.Returns("actor");
        using var content = new MemoryStream();
        var error = new IOException("staging-failure");
        files.StageAsync(StoredFileKind.Picture, StoredFileLimits.ProfilePictureBytes, "picture.png", "image/png", content, CancellationToken.None)
            .Returns(Task.FromException<StoredFileContent>(error));

        // Act
        var result = await Record.ExceptionAsync(() => sut.SetProfilePictureAsync("picture.png", "image/png", content));

        // Assert
        Assert.Same(error, result);
        Assert.Empty(context.ReceivedCalls());
        files.DidNotReceive().CleanUpBlob(Arg.Any<Guid>(), Arg.Any<Guid?>());
    }

    [Fact]
    public async Task DeleteAsync_OnMissingActorIdentity_RejectsBeforeTargetLookup()
    {
        // Arrange
        authContext.UserId.Returns((string?)null);

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(() => sut.DeleteAsync("target"));
        Assert.Empty(userManager.ReceivedCalls());
    }

    [Theory]
    [InlineData("roles")]
    [InlineData("password")]
    [InlineData("username")]
    [InlineData("email")]
    [InlineData("lockout-enabled")]
    [InlineData("lockout-end")]
    [InlineData("update")]
    [InlineData("concurrency")]
    public async Task DeleteAsync_OnIdentityFailure_StopsBeforeCleanupOrCommit(string operation)
    {
        // Arrange
        var user = new User { Id = "target" };
        authContext.UserId.Returns("actor");
        userManager.FindByIdAsync(user.Id).Returns(user);
        userManager.GetRolesAsync(user).Returns(operation == "email" ? new List<string>() : [AppRoles.User]);
        userManager.RemoveFromRolesAsync(user, Arg.Any<IEnumerable<string>>()).Returns(IdentityResult.Success);
        userManager.RemovePasswordAsync(user).Returns(IdentityResult.Success);
        userManager.SetUserNameAsync(user, Arg.Any<string>()).Returns(IdentityResult.Success);
        userManager.SetEmailAsync(user, Arg.Any<string>()).Returns(IdentityResult.Success);
        userManager.SetLockoutEnabledAsync(user, true).Returns(IdentityResult.Success);
        userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue).Returns(IdentityResult.Success);
        userManager.UpdateAsync(user).Returns(IdentityResult.Success);
        var failure = IdentityResult.Failed(new IdentityError
        {
            Code = operation == "concurrency" ? nameof(IdentityErrorDescriber.ConcurrencyFailure) : "Rejected",
            Description = "rejected",
        });
        switch (operation)
        {
            case "roles": userManager.RemoveFromRolesAsync(user, Arg.Any<IEnumerable<string>>()).Returns(failure); break;
            case "password": userManager.RemovePasswordAsync(user).Returns(failure); break;
            case "username": userManager.SetUserNameAsync(user, Arg.Any<string>()).Returns(failure); break;
            case "email": userManager.SetEmailAsync(user, Arg.Any<string>()).Returns(failure); break;
            case "lockout-enabled": userManager.SetLockoutEnabledAsync(user, true).Returns(failure); break;
            case "lockout-end": userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue).Returns(failure); break;
            default: userManager.UpdateAsync(user).Returns(failure); break;
        }
        var transaction = Substitute.For<IDbContextTransaction>();
        var database = Substitute.For<DatabaseFacade>(context);
        database.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(transaction);
        context.Database.Returns(database);

        // Act
        var error = await Record.ExceptionAsync(() => sut.DeleteAsync(user.Id));

        // Assert
        Assert.IsType(operation == "concurrency" ? typeof(ConflictException) : typeof(BusinessValidationException), error);
        Assert.Equal(operation == "concurrency" ? StringConstants.AccountChangedConcurrently : "rejected", error.Message);
        await context.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        await transaction.Received(1).DisposeAsync();
    }
}
