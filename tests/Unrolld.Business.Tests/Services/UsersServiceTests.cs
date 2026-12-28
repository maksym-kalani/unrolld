using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NodaTime;
using NSubstitute;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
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
    private readonly UsersService sut;

    public UsersServiceTests()
    {
        var context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
        sut = new UsersService(context, userManager, authContext,
            Substitute.For<IStoredFileService>(), Substitute.For<INotificationsService>(),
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
}
