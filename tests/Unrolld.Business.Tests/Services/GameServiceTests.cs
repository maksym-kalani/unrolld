using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;
using NSubstitute;
using NSubstitute.Extensions;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.StoredFiles;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class GameServiceTests
{
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly AppDbContext context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
    private readonly IStoredFileService files = Substitute.For<IStoredFileService>();
    private readonly ILogger<GameService> logger = Substitute.For<ILogger<GameService>>();
    private readonly GameService sut;

    public GameServiceTests()
    {
        sut = new GameService(context, authContext, files, logger);
    }

    public static TheoryData<string?, string?> InvalidText => new()
    {
        { null, null },
        { "   ", null },
        { "Valid\0Name", null },
        { new string('x', 201), null },
        { "Valid", new string('d', 5001) },
        { "Valid", "Description\0" }
    };

    [Theory]
    [MemberData(nameof(InvalidText))]
    public async Task CreateAsync_OnInvalidText_RejectsBeforeStorage(string? name, string? description)
    {
        // Arrange
        var request = new CreateGameRequest { Name = name!, Description = description };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [MemberData(nameof(InvalidText))]
    public async Task UpdateAsync_OnInvalidText_RejectsBeforeStorage(string? name, string? description)
    {
        // Arrange
        var request = new UpdateGameRequest { Name = name!, Description = description };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UpdateAsync(Guid.Empty, request));
        Assert.Empty(context.ReceivedCalls());
    }

    public static TheoryData<GameLinkRequest?[]> InvalidLinks => new()
    {
        { [null] },
        { [new() { Name = "Valid", Url = "https://example.test" }, null] },
        { [new() { Name = "Valid", Url = "https://example.test" }, new() { Name = "Invalid", Url = "/relative" }] },
        { [new() { Name = "   ", Url = "https://example.test" }] },
        { [new() { Name = "Name\0", Url = "https://example.test" }] },
        { [new() { Name = new string('n', 201), Url = "https://example.test" }] },
        { [new() { Name = "Name", Url = null! }] },
        { [new() { Name = "Name", Url = "https://example.test/" + new string('u', 2001 - "https://example.test/".Length) }] }
    };

    [Theory]
    [MemberData(nameof(InvalidLinks))]
    public async Task CreateAsync_OnInvalidLinks_RejectsBeforeStorage(GameLinkRequest?[] links)
    {
        var request = new CreateGameRequest { Name = "Game", Links = links };

        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [MemberData(nameof(InvalidLinks))]
    public async Task UpdateAsync_OnInvalidLinks_RejectsBeforeStorage(GameLinkRequest?[] links)
    {
        var request = new UpdateGameRequest { Name = "Changed", Links = links };

        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UpdateAsync(Guid.NewGuid(), request));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(0, 20, SortDirection.Asc, null, null)]
    [InlineData(1, 101, SortDirection.Asc, null, null)]
    [InlineData(1, 20, (SortDirection)42, null, null)]
    [InlineData(1, 20, SortDirection.Asc, "Name\0", null)]
    [InlineData(1, 20, SortDirection.Asc, null, "name\0")]
    public async Task QueryAsync_OnInvalidQuery_RejectsBeforeStorage(
        int page, int pageSize, SortDirection sortDirection, string? sortBy, string? name)
    {
        // Arrange
        var request = new GameQueryRequest
        {
            Page = page,
            PageSize = pageSize,
            SortDirection = sortDirection,
            SortBy = sortBy,
            Name = name
        };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));
    }

    [Theory]
    [InlineData(GameState.Deleted)]
    [InlineData(GameState.All)]
    public async Task QueryAsync_OnRecoveryWithoutStaffAccess_DeniesBeforeStorage(GameState state)
    {
        authContext.IsAuthorizedAsync(AppPolicies.RequireModerator).Returns(false);
        var request = new GameQueryRequest { State = state };

        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryAsync(request));

        await authContext.Received(1).IsAuthorizedAsync(AppPolicies.RequireModerator);
    }

    [Theory]
    [InlineData(GameState.Active)]
    [InlineData(GameState.Deleted)]
    [InlineData(GameState.All)]
    public async Task QueryAsync_OnSelectedProjections_MapsRecoveryAndActiveSummaries(GameState state)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireModerator).Returns(true);
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        var active = new GameRatingProjection { Entity = new Game { Id = Guid.NewGuid(), Name = "Active" }, RatingCount = 2, AverageRating = 3.5m };
        var deleted = new GameRatingProjection { Entity = new Game { Id = Guid.NewGuid(), Name = "Deleted", DeletedAt = DateTime.UnixEpoch } };
        GameRatingProjection[] selected = state switch { GameState.Active => [active], GameState.Deleted => [deleted], _ => [active, deleted] };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(7));
        var projected = new AsyncRows<GameRatingProjection>(selected);
        games.Provider.Configure().CreateQuery<GameRatingProjection>(Arg.Any<Expression>()).Returns(projected);
        var request = new GameQueryRequest { State = state, Page = 2, PageSize = 3, Name = "name", Tags = state == GameState.Active ? ["tag", "tag"] : [] };

        // Act
        var result = await sut.QueryAsync(request);

        // Assert
        Assert.Equal((2, 3, 7), (result.Page, result.PageSize, result.TotalCount));
        Assert.Equal(selected.Select(item => item.Entity.Id), result.Items.Select(item => item.Id));
        foreach (var item in result.Items)
        {
            if (item.Id == active.Entity.Id)
            {
                Assert.NotNull(item.RatingSummary);
                Assert.Equal((3.5m, 2L), (item.RatingSummary.AverageRating, item.RatingSummary.RatingCount));
            }
            else
            {
                Assert.Null(item.RatingSummary);
                Assert.Equal(DateTime.UnixEpoch, Assert.IsType<GameRecoveryResponse>(item).DeletedAt);
            }
        }
    }

    [Theory]
    [InlineData("RatingCount", SortDirection.Asc)]
    [InlineData("RatingCount", SortDirection.Desc)]
    [InlineData("AverageRating", SortDirection.Asc)]
    [InlineData("AverageRating", SortDirection.Desc)]
    public async Task QueryAsync_OnRatingSort_MapsSelectedSummaryAndCount(string field, SortDirection direction)
    {
        // Arrange
        var selected = new GameRatingProjection { Entity = new Game { Id = Guid.NewGuid(), Name = "Rated" }, RatingCount = 3, AverageRating = 4m };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(8));
        var projected = new AsyncRows<GameRatingProjection>(selected);
        games.Provider.Configure().CreateQuery<GameRatingProjection>(Arg.Any<Expression>()).Returns(projected);

        // Act
        var result = await sut.QueryAsync(new GameQueryRequest { SortBy = field, SortDirection = direction, PageSize = 3 });

        // Assert
        Assert.Equal(8, result.TotalCount);
        var item = Assert.Single(result.Items);
        Assert.Equal(selected.Entity.Id, item.Id);
        Assert.NotNull(item.RatingSummary);
        Assert.Equal((4m, 3L), (item.RatingSummary.AverageRating, item.RatingSummary.RatingCount));
        var expectedOrder = field == nameof(GameRatingSummary.RatingCount) ? nameof(Queryable.OrderBy) : nameof(Queryable.ThenBy);
        if (direction == SortDirection.Desc)
            expectedOrder += "Descending";
        var expressions = projected.Provider.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IQueryProvider.CreateQuery))
            .Select(call => call.GetArguments()[0])
            .OfType<MethodCallExpression>();
        Assert.Single(expressions, expression => expression.Method.Name == expectedOrder
            && expression.Arguments[1] is UnaryExpression { Operand: LambdaExpression { Body: MemberExpression member } }
            && member.Member.Name == field);
    }

    [Fact]
    public async Task QueryAsync_OnRatingOffsetOverflow_RejectsAfterCountBeforeItemRead()
    {
        // Arrange
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(1));

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(new GameQueryRequest { SortBy = "RatingCount", Page = int.MaxValue, PageSize = 100 }));

        // Assert
        Assert.Equal(StringConstants.PageTooLarge, error.Message);
        games.Provider.DidNotReceive().CreateQuery<GameRatingProjection>(Arg.Any<Expression>());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("ordinary")]
    [InlineData("staff")]
    public async Task GetByIdAsync_OnProjectionLookup_MapsMissingOrDetail(string category)
    {
        // Arrange
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        authContext.IsAuthorizedAsync(AppPolicies.RequireModerator).Returns(category == "staff");
        var selected = category == "missing" ? null : new GameRatingProjection { Entity = new Game { Id = Guid.NewGuid(), Name = "Game" }, AverageRating = 4m, RatingCount = 2 };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        var projected = new AsyncRows<GameRatingProjection>();
        games.Provider.Configure().CreateQuery<GameRatingProjection>(Arg.Any<Expression>()).Returns(projected);
        projected.Provider.ExecuteAsync<Task<GameRatingProjection?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(selected));
        var storedFiles = new MockQuery<StoredFile>();
        context.Set<StoredFile>().Returns(storedFiles.Rows);
        var attachments = new MockQuery<StoredFileAttachmentResponse>(new StoredFileAttachmentResponse { Id = Guid.NewGuid(), FileName = "rules.pdf", Size = 42 });
        storedFiles.Provider.CreateQuery<StoredFileAttachmentResponse>(Arg.Any<Expression>()).Returns(attachments.Rows);

        // Act
        var result = await sut.GetByIdAsync(selected?.Entity.Id ?? Guid.NewGuid());

        // Assert
        if (selected is null)
        {
            Assert.Null(result);
            Assert.Empty(authContext.ReceivedCalls());
        }
        else
        {
            Assert.NotNull(result);
            Assert.Equal((selected.Entity.Id, "Game"), (result.Id, result.Name));
            Assert.Equal("rules.pdf", Assert.Single(result.Attachments).FileName);
            Assert.NotNull(result.RatingSummary);
            Assert.Equal((4m, 2L), (result.RatingSummary.AverageRating, result.RatingSummary.RatingCount));
            await authContext.Received(1).IsAuthorizedAsync(AppPolicies.RequireModerator);
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("clear")]
    [InlineData("replace")]
    public async Task UpdateAsync_OnLoadedGame_ReplacesEditableGraphWithoutChangingIdentity(string category)
    {
        // Arrange
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        var game = new Game { Id = Guid.NewGuid(), Name = "Original", CreatedAt = DateTime.UnixEpoch, Links = [new() { Name = "Old", Url = "https://old.test" }] };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(category == "missing" ? null : game));
        MockEntry.For<Game, DateTime?>(context, game);
        var links = new MockQuery<GameLink>();
        context.Set<GameLink>().Returns(links.Rows);
        var request = new UpdateGameRequest { Name = "Changed", Links = category == "replace" ? [new() { Name = "First", Url = "https://first.test" }, new() { Name = "Second", Url = "https://second.test" }] : null };

        // Act
        var result = await sut.UpdateAsync(game.Id, request);

        // Assert
        if (category == "missing")
        {
            Assert.Null(result);
            Assert.Equal("Original", game.Name);
        }
        else
        {
            Assert.NotNull(result);
            Assert.Equal((game.Id, "Changed", DateTime.UnixEpoch), (result.Id, result.Name, result.CreatedAt));
            Assert.Null(game.Description);
            Assert.Equal(category == "replace" ? 2 : 0, game.Links.Count);
            Assert.Equal((request.Links ?? []).Select(link => link!.Name), game.Links.Select(link => link.Name));
            links.Rows.Received(category == "replace" ? 2 : 0).Add(Arg.Any<GameLink>());
        }
        await context.Received(category == "missing" ? 0 : 1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("add-missing")]
    [InlineData("add")]
    [InlineData("remove-missing")]
    [InlineData("remove-absent")]
    [InlineData("remove-present")]
    public async Task TagWrite_OnParentAndTagLookup_MapsMissingOrChangesSelectedTag(string category)
    {
        // Arrange
        var game = new Game { Id = Guid.NewGuid(), Tags = category == "remove-present" ? [new() { Value = "tag" }] : [] };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(category.EndsWith("missing", StringComparison.Ordinal) ? null : game));
        MockEntry.For<Game, DateTime?>(context, game);
        var tags = new MockQuery<GameTag>();
        context.Set<GameTag>().Returns(tags.Rows);
        Func<Task> action = category.StartsWith("add", StringComparison.Ordinal)
            ? () => sut.AddTagAsync(game.Id, new GameTagRequest { Value = "tag" })
            : () => sut.RemoveTagAsync(game.Id, new GameTagRequest { Value = "tag" });

        // Act
        var error = await Record.ExceptionAsync(action);

        // Assert
        if (category.EndsWith("missing", StringComparison.Ordinal))
            Assert.IsType<NotFoundException>(error);
        else
            Assert.Null(error);
        tags.Rows.Received(category == "add" ? 1 : 0).Add(Arg.Is<GameTag>(tag => tag.GameId == game.Id && tag.Value == "tag"));
        tags.Rows.Received(category == "remove-present" ? 1 : 0).Remove(Arg.Any<GameTag>());
        await context.Received(category is "add" or "remove-present" ? 1 : 0).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DeleteOrRestore_OnLookup_ReturnsBooleanAndChangesOnlyDeletionTime(bool restore, bool found)
    {
        // Arrange
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        var game = new Game { Id = Guid.NewGuid(), Name = "Game", CreatedAt = DateTime.UnixEpoch, DeletedAt = restore ? DateTime.UnixEpoch : null };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(found ? game : null));

        // Act
        var result = restore ? await sut.RestoreAsync(game.Id) : await sut.DeleteAsync(game.Id);

        // Assert
        Assert.Equal(found, result);
        if (found)
            Assert.Equal(!restore, game.DeletedAt.HasValue);
        Assert.Equal(("Game", DateTime.UnixEpoch), (game.Name, game.CreatedAt));
        await context.Received(found ? 1 : 0).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetCatalogPictureAsync_OnMissingDatabaseValues_RejectsAndCleansNewBlob()
    {
        // Arrange
        var setup = ConfigureFiles();
        using var content = new MemoryStream();

        // Act & Assert
        await Assert.ThrowsAsync<ConflictException>(() => sut.SetCatalogPictureAsync(setup.Game.Id, StoredFileCatalogPictureSlot.Logo, "picture.png", "image/png", content));
        setup.Stored.Rows.DidNotReceive().Add(Arg.Any<StoredFile>());
        files.Received(1).CleanUpBlob(setup.Staged.BlobKey, null);
    }

    [Fact]
    public async Task RemoveCatalogPictureAsync_OnMissingDatabaseValues_RejectsWithoutFileRemoval()
    {
        // Arrange
        var setup = ConfigureFiles();

        // Act & Assert
        await Assert.ThrowsAsync<ConflictException>(() => sut.RemoveCatalogPictureAsync(setup.Game.Id, StoredFileCatalogPictureSlot.Logo));
        setup.Stored.Rows.DidNotReceive().Remove(Arg.Any<StoredFile>());
        Assert.DoesNotContain(files.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(IStoredFileService.CleanUpBlob));
    }

    [Theory]
    [InlineData("missing-parent")]
    [InlineData("cap")]
    [InlineData("add")]
    public async Task WriteAttachmentAsync_OnAddDependencyResults_RejectsOrAddsMetadata(string outcome)
    {
        // Arrange
        var setup = ConfigureFiles();
        if (outcome == "missing-parent")
            ((Microsoft.EntityFrameworkCore.Query.IAsyncQueryProvider)((IQueryable<Game>)context.Games).Provider)
                .ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Game?>(null));
        setup.Stored.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(outcome == "cap" ? 10 : 9));
        using var content = new MemoryStream();

        // Act
        var error = await Record.ExceptionAsync(() => sut.WriteAttachmentAsync(setup.Game.Id, null, "rules.pdf", "application/pdf", content));

        // Assert
        if (outcome == "add")
        {
            Assert.Null(error);
            setup.Stored.Rows.Received(1).Add(Arg.Is<StoredFile>(file => file.Kind == StoredFileKind.Attachment && file.GameId == setup.Game.Id && file.BlobKey == setup.Staged.BlobKey));
            await setup.Transaction.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        }
        else
        {
            Assert.IsType(outcome == "cap" ? typeof(ConflictException) : typeof(NotFoundException), error);
            files.Received(1).CleanUpBlob(setup.Staged.BlobKey, null);
            await setup.Transaction.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteAttachmentAsync_OnReplacementLookup_PreservesIdentityOrReturnsNotFound(bool found)
    {
        // Arrange
        var setup = ConfigureFiles();
        var file = new StoredFile { Id = Guid.NewGuid(), GameId = setup.Game.Id, Kind = StoredFileKind.Attachment, BlobKey = Guid.NewGuid(), CreatedAt = DateTime.UnixEpoch };
        var priorBlob = file.BlobKey;
        setup.Stored.Provider.ExecuteAsync<Task<StoredFile?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(found ? file : null));
        using var content = new MemoryStream();

        // Act
        var error = await Record.ExceptionAsync(() => sut.WriteAttachmentAsync(setup.Game.Id, file.Id, "rules.pdf", "application/pdf", content));

        // Assert
        if (found)
        {
            Assert.Null(error);
            Assert.Equal((setup.Staged.BlobKey, "uploader", DateTime.UnixEpoch), (file.BlobKey, file.UploaderId, file.CreatedAt));
            files.Received(1).CleanUpBlob(priorBlob, file.Id);
        }
        else
        {
            Assert.IsType<NotFoundException>(error);
            Assert.Equal(priorBlob, file.BlobKey);
            files.Received(1).CleanUpBlob(setup.Staged.BlobKey, null);
        }
    }

    [Theory]
    [InlineData("attachment-missing")]
    [InlineData("attachment")]
    public async Task RemoveAttachmentAsync_OnSelectedMetadata_RemovesReferenceBeforeBlob(string outcome)
    {
        // Arrange
        var setup = ConfigureFiles();
        var file = new StoredFile { Id = Guid.NewGuid(), BlobKey = Guid.NewGuid() };
        setup.Stored.Provider.ExecuteAsync<Task<StoredFile?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(outcome == "attachment-missing" ? null : file));
        Func<Task> action = () => sut.RemoveAttachmentAsync(setup.Game.Id, file.Id);

        // Act
        var error = await Record.ExceptionAsync(action);

        // Assert
        var removed = outcome == "attachment";
        if (removed)
        {
            Assert.Null(error);
            Assert.Null(setup.Game.LogoId);
        }
        else
            Assert.IsType<NotFoundException>(error);
        setup.Stored.Rows.Received(removed ? 1 : 0).Remove(file);
        files.Received(removed ? 1 : 0).CleanUpBlob(file.BlobKey, file.Id);
    }

    [Fact]
    public async Task RemoveAttachmentAsync_OnCommitFailure_PreservesBlobAndOriginalException()
    {
        // Arrange
        var setup = ConfigureFiles();
        var error = new IOException("commit-failure");
        setup.Transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(error));

        // Act
        var result = await Assert.ThrowsAsync<IOException>(() => sut.RemoveAttachmentAsync(setup.Game.Id, Guid.NewGuid()));

        // Assert
        Assert.Same(error, result);
        files.DidNotReceive().CleanUpBlob(Arg.Any<Guid>(), Arg.Any<Guid?>());
        await setup.Transaction.Received(1).DisposeAsync();
    }

    [Theory]
    [InlineData("picture", "begin")]
    [InlineData("picture", "save")]
    [InlineData("picture", "serialization")]
    [InlineData("add", "begin")]
    [InlineData("add", "save")]
    [InlineData("add", "serialization")]
    [InlineData("add", "commit")]
    [InlineData("replace", "begin")]
    [InlineData("replace", "save")]
    [InlineData("replace", "serialization")]
    [InlineData("replace", "commit")]
    public async Task FileWrite_OnDependencyFailure_MapsSerializationAndKeepsUnconfirmedBlobs(string operation, string phase)
    {
        // Arrange
        var setup = ConfigureFiles();
        Exception failure = phase == "serialization" ? new DbUpdateException("write", new PostgresException("serialization", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure)) : new IOException("selected-failure");
        if (phase == "begin")
        {
            context.Database.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<IDbContextTransaction>(failure));
            var strategy = ((IDatabaseFacadeDependenciesAccessor)context.Database).Dependencies.ExecutionStrategy;
            strategy.ExecuteAsync<DatabaseFacade, IDbContextTransaction>(Arg.Any<DatabaseFacade>(), Arg.Any<Func<DbContext, DatabaseFacade, CancellationToken, Task<IDbContextTransaction>>>(), Arg.Any<Func<DbContext, DatabaseFacade, CancellationToken, Task<ExecutionResult<IDbContextTransaction>>>>(), Arg.Any<CancellationToken>()).Returns(Task.FromException<IDbContextTransaction>(failure));
        }
        else if (phase == "commit")
            setup.Transaction.CommitAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(failure));
        else
            context.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException<int>(failure));
        using var content = new MemoryStream();
        Func<Task> action = operation == "picture"
            ? () => sut.SetCatalogPictureAsync(setup.Game.Id, StoredFileCatalogPictureSlot.Logo, "picture.png", "image/png", content)
            : () => sut.WriteAttachmentAsync(setup.Game.Id, operation == "replace" ? Guid.NewGuid() : null, "rules.pdf", "application/pdf", content);

        // Act
        var error = await Record.ExceptionAsync(action);

        // Assert
        if (phase == "serialization")
            Assert.IsType<ConflictException>(error);
        else
            Assert.Same(failure, error);
        files.Received(phase == "commit" ? 0 : 1).CleanUpBlob(setup.Staged.BlobKey, null);
        await setup.Transaction.Received(phase == "begin" ? 0 : 1).DisposeAsync();
    }

    private (Game Game, MockQuery<StoredFile> Stored, IDbContextTransaction Transaction, StoredFileContent Staged) ConfigureFiles()
    {
        authContext.UserId.Returns("uploader");
        var game = new Game { Id = Guid.NewGuid() };
        var games = new MockQuery<Game>();
        context.Set<Game>().Returns(games.Rows);
        games.Provider.ExecuteAsync<Task<Game?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<Game?>(game));
        var entry = MockEntry.For<Game, DateTime?>(context, game);
        entry.GetDatabaseValuesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<PropertyValues?>(null));
        var stored = new MockQuery<StoredFile>();
        context.Set<StoredFile>().Returns(stored.Rows);
        stored.Provider.ExecuteAsync<Task<int>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(9));
        stored.Provider.ExecuteAsync<Task<StoredFile?>>(Arg.Any<Expression>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<StoredFile?>(new StoredFile { Id = Guid.NewGuid(), BlobKey = Guid.NewGuid(), Kind = StoredFileKind.Attachment }));
        var staged = new StoredFileContent { BlobKey = Guid.NewGuid(), FileName = "rules.pdf", MediaType = "application/pdf", Size = 42 };
        files.StageAsync(Arg.Any<StoredFileKind>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(staged);
        return (game, stored, MockDbContext.Transaction(context), staged);
    }

    [Theory]
    [InlineData(GameState.All, "tags")]
    [InlineData(GameState.Deleted, "RatingCount")]
    [InlineData(GameState.All, "AverageRating")]
    public async Task QueryAsync_OnAuthorizedRecoveryWithActiveOnlyInputs_RejectsBeforeStorage(GameState state, string input)
    {
        // Arrange
        authContext.IsAuthorizedAsync(AppPolicies.RequireModerator).Returns(true);
        var request = new GameQueryRequest
        {
            State = state,
            Tags = input == "tags" ? ["tag"] : null,
            SortBy = input == "tags" ? null : input,
        };

        // Act
        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(request));

        // Assert
        if (input == "tags")
            Assert.Equal(StringConstants.GameTagsRequireActiveState, error.Message);
        else
            Assert.Contains(input, error.Message, StringComparison.Ordinal);
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task CreateAsync_OnValidGraph_AddsEveryLinkAndReturnsGeneratedIdentity(int linkCount)
    {
        // Arrange
        var debug = linkCount == 2;
        logger.IsEnabled(LogLevel.Debug).Returns(debug);
        var rows = Substitute.For<DbSet<Game>>();
        context.Set<Game>().Returns(rows);
        Game? added = null;
        rows.When(set => set.Add(Arg.Any<Game>())).Do(call => added = call.Arg<Game>());
        GameLinkRequest[] links = [new() { Name = "First", Url = "https://first.test" }, new() { Name = "Second", Url = "ftp://second.test" }];
        var request = new CreateGameRequest { Name = " Exact game ", Description = "Description", Links = linkCount < 0 ? null : links.Take(linkCount).ToArray() };
        using var cancellation = new CancellationTokenSource();
        var before = DateTime.UtcNow;

        // Act
        var result = await sut.CreateAsync(request, cancellation.Token);

        // Assert
        Assert.NotNull(added);
        Assert.NotEqual(Guid.Empty, added.Id);
        Assert.Equal(added.Id, result.Id);
        Assert.Equal(request.Name, added.Name);
        Assert.Equal(request.Description, added.Description);
        Assert.InRange(added.CreatedAt, before, DateTime.UtcNow);
        Assert.Equal(added.CreatedAt, result.CreatedAt);
        Assert.Equal(Math.Max(0, linkCount), added.Links.Count);
        Assert.Equal((request.Links ?? []).Select(link => (link!.Name, link.Url)), added.Links.Select(link => (link.Name, link.Url)));
        Assert.Equal(added.Links.Select(link => (link.Name, link.Url)), result.Links.Select(link => (link.Name, link.Url)));
        Assert.All(added.Links, link => Assert.NotEqual(Guid.Empty, link.Id));
        Assert.Equal(added.Links.Count, added.Links.Select(link => link.Id).Distinct().Count());
        await context.Received(1).SaveChangesAsync(cancellation.Token);
        var logs = logger.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log)).ToArray();
        if (debug)
        {
            var arguments = Assert.Single(logs).GetArguments();
            Assert.Equal(LogLevel.Debug, arguments[0]);
            var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]).ToDictionary();
            Assert.Equal("Created game {Id} with name {Name}", state["{OriginalFormat}"]);
            Assert.Equal(added.Id, state["Id"]);
            Assert.Equal(request.Name, state["Name"]);
        }
        else
            Assert.Empty(logs);
    }

    [Theory]
    [InlineData("picture")]
    [InlineData("add")]
    [InlineData("replace")]
    public async Task FileWrite_OnMissingIdentity_RejectsBeforeStaging(string operation)
    {
        // Arrange
        authContext.UserId.Returns((string?)null);
        using var content = new MemoryStream();
        Func<Task> action = operation == "picture"
            ? () => sut.SetCatalogPictureAsync(Guid.NewGuid(), StoredFileCatalogPictureSlot.Logo, "file.png", "image/png", content)
            : () => sut.WriteAttachmentAsync(Guid.NewGuid(), operation == "replace" ? Guid.NewGuid() : null, "file.pdf", "application/pdf", content);

        // Act & Assert
        await Assert.ThrowsAsync<AuthenticationException>(action);
        Assert.Empty(files.ReceivedCalls());
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("picture")]
    [InlineData("add")]
    [InlineData("replace")]
    public async Task FileWrite_OnStagingFailure_DoesNotStartDatabaseWrite(string operation)
    {
        // Arrange
        authContext.UserId.Returns("uploader");
        using var content = new MemoryStream();
        var error = new IOException("staging-failure");
        files.StageAsync(Arg.Any<StoredFileKind>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string>(), content, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<StoredFileContent>(error));
        var picture = operation == "picture";
        Func<Task> action = picture
            ? () => sut.SetCatalogPictureAsync(Guid.NewGuid(), StoredFileCatalogPictureSlot.Logo, "file.png", "image/png", content)
            : () => sut.WriteAttachmentAsync(Guid.NewGuid(), operation == "replace" ? Guid.NewGuid() : null, "file.pdf", "application/pdf", content);

        // Act
        var result = await Record.ExceptionAsync(action);

        // Assert
        Assert.Same(error, result);
        await files.Received(1).StageAsync(picture ? StoredFileKind.Picture : StoredFileKind.Attachment,
            picture ? StoredFileLimits.CatalogPictureBytes : StoredFileLimits.AttachmentBytes,
            picture ? "file.png" : "file.pdf", picture ? "image/png" : "application/pdf", content, CancellationToken.None);
        files.DidNotReceive().CleanUpBlob(Arg.Any<Guid>(), Arg.Any<Guid?>());
        Assert.Empty(context.ReceivedCalls());
    }
}
