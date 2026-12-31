using Microsoft.AspNetCore.Identity;
using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Auth;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class UserMapperTests
{
    [Fact]
    public void ToEntity_OnRegistration_MapsOnlyProfileFieldsAndCreationTime()
    {
        // Arrange
        var request = new RegisterRequest { UserName = "Member", Email = "Member@Example.test", Password = "Valid123!" };
        var before = DateTime.UtcNow;

        // Act
        var result = request.ToEntity();

        // Assert
        Assert.Equal(request.UserName, result.UserName);
        Assert.Equal(request.Email, result.Email);
        Assert.InRange(result.CreatedAt, before, DateTime.UtcNow);
        Assert.Equal(0L, result.Id);
        Assert.Null(result.PasswordHash);
        Assert.Null(result.NormalizedUserName);
        Assert.Null(result.NormalizedEmail);
        Assert.Empty(result.UserRoles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToDirectoryResponse_OnProjection_MapsIdentityAndOptionalPicture(bool hasPicture)
    {
        // Arrange
        var projection = new UserDirectoryProjection
        {
            Id = 27L,
            UserName = "Member",
            ProfilePictureId = hasPicture ? 203L : null,
        };

        // Act
        var result = projection.ToDirectoryResponse();

        // Assert
        Assert.Equal(projection.Id, result.Id);
        Assert.Equal(projection.UserName, result.UserName);
        Assert.Equal(projection.ProfilePictureId, result.ProfilePictureId);
    }

    [Fact]
    public void ToProfileResponse_OnPopulatedProfile_MapsFieldsAndOrdersLinks()
    {
        // Arrange
        var first = new UserProfileLink { Label = "First", Url = "https://first.test", Position = 10 };
        var second = new UserProfileLink { Label = "Second", Url = "https://second.test", Position = 20 };
        var game = new Game { Id = 204L, Name = "Game", LogoId = 205L };
        var withoutLogo = new Game { Id = 206L, Name = "Without logo" };
        var user = new User
        {
            Id = 27L,
            UserName = "Member",
            CreatedAt = DateTime.UnixEpoch,
            ProfilePictureId = 207L,
            UserRoles = [new() { Role = new IdentityRole<long>("User") }, new() { Role = new IdentityRole<long>("Moderator") }],
            ProfileLinks = [second, first],
            FavoriteGames = [new() { GameId = game.Id, Game = game }, new() { GameId = withoutLogo.Id, Game = withoutLogo }],
        };

        // Act
        var result = user.ToProfileResponse(isFollowing: true);

        // Assert
        Assert.Equal((user.Id, user.UserName, user.CreatedAt, user.ProfilePictureId),
            (result.Id, result.UserName, result.CreatedAt, result.ProfilePictureId));
        Assert.Equal(["User", "Moderator"], result.Roles);
        Assert.True(result.IsFollowing);
        Assert.Collection(result.Links,
            link => Assert.Equal((first.Label, first.Url), (link.Label, link.Url)),
            link => Assert.Equal((second.Label, second.Url), (link.Label, link.Url)));
        Assert.Collection(result.Favorites,
            favorite => Assert.Equal((game.Id, game.Name, game.LogoId), (favorite.GameId, favorite.Name, favorite.LogoId)),
            favorite => Assert.Equal((withoutLogo.Id, withoutLogo.Name, withoutLogo.LogoId), (favorite.GameId, favorite.Name, favorite.LogoId)));
    }

    [Fact]
    public void ToProfileResponse_OnEmptyProfile_UsesEmptyNameAndCollections()
    {
        // Arrange
        var user = new User { UserName = null };

        // Act
        var result = user.ToProfileResponse(isFollowing: false);

        // Assert
        Assert.Equal(string.Empty, result.UserName);
        Assert.Null(result.ProfilePictureId);
        Assert.Empty(result.Roles);
        Assert.Empty(result.Links);
        Assert.Empty(result.Favorites);
        Assert.False(result.IsFollowing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToStaffResponse_OnStoredPersonalFields_MapsActiveUserAndHidesDeletedUserFields(bool deleted)
    {
        // Arrange
        var user = new User
        {
            Id = 27L,
            UserName = "Member",
            Email = "member@example.test",
            CreatedAt = DateTime.UnixEpoch,
            DeletedAt = deleted ? DateTime.UnixEpoch.AddDays(1) : null,
            UserRoles = [new() { Role = new IdentityRole<long>("User") }],
            ProfileLinks =
            [
                new() { Label = "Second", Url = "https://second.test", Position = 2 },
                new() { Label = "First", Url = "https://first.test", Position = 1 },
            ],
        };

        // Act
        var result = user.ToStaffResponse(isBanned: true);

        // Assert
        Assert.Equal((user.Id, user.UserName, user.CreatedAt), (result.Id, result.UserName, result.CreatedAt));
        Assert.True(result.IsBanned);
        Assert.Equal(deleted, result.IsDeleted);
        if (deleted)
        {
            Assert.Null(result.Email);
            Assert.Null(result.Roles);
            Assert.Null(result.Links);
        }
        else
        {
            Assert.Equal(user.Email, result.Email);
            Assert.Equal("User", Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<string>>(result.Roles)));
            Assert.Collection(Assert.IsAssignableFrom<IReadOnlyList<UserProfileLinkResponse>>(result.Links),
                link => Assert.Equal(("First", "https://first.test"), (link.Label, link.Url)),
                link => Assert.Equal(("Second", "https://second.test"), (link.Label, link.Url)));
        }
    }

    [Theory]
    [InlineData(false, false, 112L)]
    [InlineData(false, true, null)]
    [InlineData(true, false, null)]
    public void ToStaffResponse_OnProfilePicture_ReturnsOnlyVisiblePicture(bool deleted, bool banned, long? expected)
    {
        var user = new User { ProfilePictureId = 112L, DeletedAt = deleted ? DateTime.UnixEpoch : null };

        var result = user.ToStaffResponse(banned);

        Assert.Equal(expected, result.ProfilePictureId);
    }

    [Fact]
    public void ToStaffResponse_OnActiveUserWithoutPersonalFields_UsesEmptyValues()
    {
        // Arrange
        var user = new User { UserName = null, Email = null };

        // Act
        var result = user.ToStaffResponse(isBanned: false);

        // Assert
        Assert.Equal(string.Empty, result.UserName);
        Assert.Equal(string.Empty, result.Email);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<string>>(result.Roles));
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<UserProfileLinkResponse>>(result.Links));
        Assert.False(result.IsBanned);
        Assert.False(result.IsDeleted);
    }
}
