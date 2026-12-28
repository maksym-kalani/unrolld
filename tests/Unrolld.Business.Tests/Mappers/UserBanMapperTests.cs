using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class UserBanMapperTests
{
    [Fact]
    public void ToResponse_OnLiftedBanWithActors_MapsHistoryAndEmails()
    {
        // Arrange
        var ban = new UserBan
        {
            Id = Guid.NewGuid(),
            UserId = "member",
            User = new User { Email = "member@example.test" },
            BannedAt = DateTime.UnixEpoch,
            BannedUntil = DateTime.UnixEpoch.AddDays(2),
            Reason = "Ban reason",
            BannedByUser = new User { Email = "moderator@example.test" },
            UnbannedAt = DateTime.UnixEpoch.AddDays(1),
            UnbannedByUser = new User { Email = "admin@example.test" },
            UnbanReason = "Lift reason",
        };

        // Act
        var result = ban.ToResponse();

        // Assert
        Assert.Equal(ban.Id, result.Id);
        Assert.Equal(ban.UserId, result.UserId);
        Assert.Equal(ban.User.Email, result.UserEmail);
        Assert.Equal(ban.BannedAt, result.BannedAt);
        Assert.Equal(ban.BannedUntil, result.BannedUntil);
        Assert.Equal(ban.Reason, result.Reason);
        Assert.Equal(ban.BannedByUser.Email, result.BannedByEmail);
        Assert.Equal(ban.UnbannedAt, result.UnbannedAt);
        Assert.Equal(ban.UnbannedByUser.Email, result.UnbannedByEmail);
        Assert.Equal(ban.UnbanReason, result.UnbanReason);
        Assert.False(result.IsActive);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ToResponse_OnMissingActorAndTargetEmail_PreservesNullActorAndUsesEmptyTargetEmail(bool missingBanningActor)
    {
        // Arrange
        var actor = new User { Email = "actor@example.test" };
        var ban = new UserBan
        {
            User = new User { Email = null },
            BannedByUser = missingBanningActor ? null : actor,
            UnbannedByUser = missingBanningActor ? actor : null,
        };

        // Act
        var result = ban.ToResponse();

        // Assert
        Assert.Equal(string.Empty, result.UserEmail);
        Assert.Equal(missingBanningActor ? null : actor.Email, result.BannedByEmail);
        Assert.Equal(missingBanningActor ? actor.Email : null, result.UnbannedByEmail);
        Assert.Null(result.BannedUntil);
        Assert.Null(result.UnbannedAt);
        Assert.Null(result.UnbanReason);
        Assert.True(result.IsActive);
    }
}
