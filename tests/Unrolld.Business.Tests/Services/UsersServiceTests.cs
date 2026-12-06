using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
    private readonly UserManager<AppUser> userManager = Substitute.For<UserManager<AppUser>>(
        Substitute.For<IUserStore<AppUser>>(), null, null, null, null, null, null, null, null);
    private readonly IAuthContext authContext = Substitute.For<IAuthContext>();
    private readonly AppDbContext context = Substitute.For<AppDbContext>(new DbContextOptions<AppDbContext>());
    private readonly UsersService sut;

    public UsersServiceTests()
    {
        sut = new UsersService(context, userManager, authContext, Substitute.For<ILogger<UsersService>>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueryAsync_OnUnrecognizedActor_RejectsBeforeValidation(bool staff)
    {
        // Arrange
        authContext.UserId.Returns("actor");

        // Act & Assert
        if (staff)
            await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryStaffAsync(
                new StaffUserQueryRequest { Search = "invalid\0", Page = 0 }));
        else
            await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryAsync(
                new UserQueryRequest { Search = "invalid\0", Page = 0 }));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QueryAsync_OnMissingActor_RejectsBeforeValidation(bool staff)
    {
        // Arrange
        authContext.UserId.Returns((string?)null);

        // Act & Assert
        if (staff)
            await Assert.ThrowsAsync<AuthenticationException>(() => sut.QueryStaffAsync(null!));
        else
            await Assert.ThrowsAsync<AuthenticationException>(() => sut.QueryAsync(null!));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Unknown")]
    public async Task QueryStaffAsync_OnNonStaffRole_RejectsBeforeValidation(string role)
    {
        // Arrange
        authContext.UserId.Returns("actor");
        authContext.HasRole(role).Returns(true);

        // Act & Assert
        await Assert.ThrowsAsync<AuthorizationException>(() => sut.QueryStaffAsync(null!));
        Assert.Empty(context.ReceivedCalls());
    }

    [Theory]
    [InlineData("User", false)]
    [InlineData("Moderator", false)]
    [InlineData("Admin", false)]
    [InlineData("Moderator", true)]
    [InlineData("Admin", true)]
    public async Task QueryAsync_OnAuthorizedRole_ValidatesBeforeStorage(string role, bool staff)
    {
        // Arrange
        authContext.UserId.Returns("actor");
        authContext.HasRole(role).Returns(true);

        // Act & Assert
        if (staff)
            await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryStaffAsync(null!));
        else
            await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryAsync(null!));
    }

    public static TheoryData<string?, string?> InvalidFilters => new()
    {
        { "name\0", null },
        { new string('s', 257), null },
        { null, "Role\0" },
        { null, new string('r', 257) }
    };

    [Theory]
    [MemberData(nameof(InvalidFilters))]
    public async Task QueryStaffAsync_OnInvalidFilter_RejectsBeforeStorage(string? search, string? role)
    {
        // Arrange
        authContext.UserId.Returns("actor");
        authContext.HasRole("Moderator").Returns(true);
        var request = new StaffUserQueryRequest { Search = search, Role = role };

        // Act & Assert
        await Assert.ThrowsAsync<BusinessValidationException>(() => sut.QueryStaffAsync(request));
    }

    [Fact]
    public async Task QueryAsync_OnInvalidSortDirection_RejectsBeforeStorage()
    {
        // Arrange
        authContext.UserId.Returns("actor");
        authContext.HasRole("User").Returns(true);
        var request = new UserQueryRequest { SortDirection = (SortDirection)42 };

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
        userManager.FindByIdAsync("target").Returns((AppUser?)null);

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => sut.DeleteAsync("target"));
    }

    [Fact]
    public async Task DeleteAsync_OnDeletedAccount_ReturnsConflict()
    {
        // Arrange
        authContext.UserId.Returns("actor");
        userManager.FindByIdAsync("target").Returns(new AppUser { Id = "target", DeletedAt = DateTime.UnixEpoch });

        // Act
        var error = await Assert.ThrowsAsync<ConflictException>(() => sut.DeleteAsync("target"));

        // Assert
        Assert.Equal(StringConstants.UserAlreadyDeleted, error.Message);
    }
}
