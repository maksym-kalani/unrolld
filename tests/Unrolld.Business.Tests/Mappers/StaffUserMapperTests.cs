using Microsoft.AspNetCore.Identity;
using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class StaffUserMapperTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ToStaffResponse_OnEntity_MapsEvaluatedStatusWithoutDeletedIdentity(bool deleted, bool banned)
    {
        // Arrange
        var entity = new AppUser
        {
            Id = "former-id",
            UserName = "deleted-user-former-id",
            Email = "deleted-former-id@deleted.invalid",
            CreatedAt = DateTime.UnixEpoch,
            DeletedAt = deleted ? DateTime.UnixEpoch.AddDays(1) : null,
            UserRoles = [new AppUserRole { Role = new IdentityRole("Moderator") }],
        };

        // Act
        var result = entity.ToStaffResponse(banned);

        // Assert
        Assert.Equal(entity.CreatedAt, result.CreatedAt);
        Assert.Equal(banned, result.IsBanned);
        Assert.Equal(deleted, result.IsDeleted);
        if (deleted)
        {
            Assert.Null(result.Id);
            Assert.Equal("deleted user", result.UserName);
            Assert.Null(result.Email);
            Assert.Null(result.Roles);
        }
        else
        {
            Assert.Equal(entity.Id, result.Id);
            Assert.Equal(entity.UserName, result.UserName);
            Assert.Equal(entity.Email, result.Email);
            Assert.NotNull(result.Roles);
            Assert.Equal("Moderator", Assert.Single(result.Roles));
        }
        Assert.Equal("former-id", entity.Id);
        Assert.Equal("deleted-user-former-id", entity.UserName);
        Assert.Single(entity.UserRoles);
    }
}
