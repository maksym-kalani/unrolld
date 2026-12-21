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
    private readonly GameSystemService sut;

    public GameSystemServiceTests()
    {
        sut = new GameSystemService(Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>()),
            authContext, Substitute.For<ILogger<GameSystemService>>());
    }

    public static TheoryData<string?, string?, string?> InvalidText => new()
    {
        { null, null, null },
        { "   ", null, null },
        { "Valid\0Name", null, null },
        { new string('x', 201), null, null },
        { "Valid", new string('d', 2001), null },
        { "Valid", "Description\0", null },
        { "Valid", null, new string('c', 501) },
        { "Valid", null, "cover\0" }
    };

    [Theory]
    [MemberData(nameof(InvalidText))]
    public async Task CreateAsync_OnInvalidText_RejectsBeforeStorage(string? name, string? description, string? coverImageUrl)
    {
        // Arrange
        var request = new CreateGameSystemRequest { Name = name!, Description = description, CoverImageUrl = coverImageUrl };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.CreateAsync(request));
    }

    [Theory]
    [MemberData(nameof(InvalidText))]
    public async Task UpdateAsync_OnInvalidText_RejectsBeforeStorage(string? name, string? description, string? coverImageUrl)
    {
        // Arrange
        var request = new UpdateGameSystemRequest { Name = name!, Description = description, CoverImageUrl = coverImageUrl };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.UpdateAsync(Guid.Empty, request));
    }

    [Theory]
    [InlineData(0, 20, SortDirection.Asc, null, null)]
    [InlineData(1, 101, SortDirection.Asc, null, null)]
    [InlineData(1, 20, (SortDirection)42, null, null)]
    [InlineData(1, 20, SortDirection.Asc, "Name\0", null)]
    [InlineData(1, 20, SortDirection.Asc, null, "name\0")]
    public async Task GetAllAsync_OnInvalidQuery_RejectsBeforeStorage(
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
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.GetAllAsync(request));
    }

    [Theory]
    [InlineData(GameSystemState.Deleted)]
    [InlineData(GameSystemState.All)]
    public async Task GetAllAsync_OnRecoveryWithoutStaffAccess_DeniesBeforeStorage(GameSystemState state)
    {
        authContext.IsAuthorizedAsync(AppPolicies.RequireModerator).Returns(false);
        var request = new GameSystemQueryRequest { State = state };

        await Assert.ThrowsAsync<AuthorizationException>(() => sut.GetAllAsync(request));

        await authContext.Received(1).IsAuthorizedAsync(AppPolicies.RequireModerator);
    }
}
