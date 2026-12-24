using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Services;
using Unrolld.Data;

namespace Unrolld.Business.Tests.Services;

public sealed class GameSystemServiceTests
{
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly AppDbContext context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
    private readonly GameSystemService sut;

    public GameSystemServiceTests()
    {
        sut = new GameSystemService(context, authContext, Substitute.For<IStoredFileService>(),
            Substitute.For<ILogger<GameSystemService>>());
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
        var request = new CreateGameSystemRequest { Name = name!, Description = description };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [MemberData(nameof(InvalidText))]
    public async Task UpdateAsync_OnInvalidText_RejectsBeforeStorage(string? name, string? description)
    {
        // Arrange
        var request = new UpdateGameSystemRequest { Name = name!, Description = description };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UpdateAsync(Guid.Empty, request));
        Assert.Empty(context.ReceivedCalls());
    }

    public static TheoryData<GameSystemLinkRequest?[]> InvalidLinks => new()
    {
        { [null] },
        { [new() { Name = "Valid", Url = "https://example.test" }, null] },
        { [new() { Name = "Valid", Url = "https://example.test" }, new() { Name = "Invalid", Url = "/relative" }] },
        { [new() { Name = "   ", Url = "https://example.test" }] },
        { [new() { Name = "Name\0", Url = "https://example.test" }] },
        { [new() { Name = new string('n', 201), Url = "https://example.test" }] },
        { [new() { Name = "Name", Url = null! }] },
        { [new() { Name = "Name", Url = "https://example.test/" + new string('u', 2001 - "https://example.test/".Length) }] },
        { [new() { Name = "Name", Url = "ftp://example.test" }] },
        { [new() { Name = "Name", Url = "https://" }] }
    };

    [Theory]
    [MemberData(nameof(InvalidLinks))]
    public async Task CreateAsync_OnInvalidLinks_RejectsBeforeStorage(GameSystemLinkRequest?[] links)
    {
        var request = new CreateGameSystemRequest { Name = "System", Links = links };

        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [MemberData(nameof(InvalidLinks))]
    public async Task UpdateAsync_OnInvalidLinks_RejectsBeforeStorage(GameSystemLinkRequest?[] links)
    {
        var request = new UpdateGameSystemRequest { Name = "Changed", Links = links };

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
        var request = new GameSystemQueryRequest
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
    [InlineData(GameSystemState.Deleted)]
    [InlineData(GameSystemState.All)]
    public async Task QueryAsync_OnRecoveryWithoutStaffAccess_DeniesBeforeStorage(GameSystemState state)
    {
        authContext.IsAuthorizedAsync(AppPolicies.RequireModerator).Returns(false);
        var request = new GameSystemQueryRequest { State = state };

        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryAsync(request));

        await authContext.Received(1).IsAuthorizedAsync(AppPolicies.RequireModerator);
    }
}
