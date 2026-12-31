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
            Id = 216L,
            UserId = 27L,
            User = new User { UserName = "member", Email = "member@example.test" },
            BannedAt = DateTime.UnixEpoch,
            BannedUntil = DateTime.UnixEpoch.AddDays(2),
            Reason = "Ban reason",
            BannedByUserId = 28L,
            BannedByUser = new User { UserName = "moderator", Email = "moderator@example.test" },
            UnbannedAt = DateTime.UnixEpoch.AddDays(1),
            UnbannedByUserId = 29L,
            UnbannedByUser = new User { UserName = "admin", Email = "admin@example.test" },
            UnbanReason = "Lift reason",
        };

        // Act
        var result = ban.ToResponse(DateTime.UnixEpoch.AddDays(1));

        // Assert
        Assert.Equal(ban.Id, result.Id);
        Assert.Equal(ban.UserId, result.UserId);
        Assert.Equal(ban.User.UserName, result.UserName);
        Assert.Equal(ban.BannedByUserId, result.BannedByUserId);
        Assert.Equal(ban.BannedByUser.UserName, result.BannedByUserName);
        Assert.Equal(ban.UnbannedByUserId, result.UnbannedByUserId);
        Assert.Equal(ban.UnbannedByUser.UserName, result.UnbannedByUserName);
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
        var actor = new User { Id = 30L, UserName = "actor", Email = "actor@example.test" };
        var ban = new UserBan
        {
            User = new User { Email = null },
            BannedByUserId = missingBanningActor ? null : actor.Id,
            BannedByUser = missingBanningActor ? null : actor,
            UnbannedByUserId = missingBanningActor ? actor.Id : null,
            UnbannedByUser = missingBanningActor ? actor : null,
        };

        // Act
        var result = ban.ToResponse(DateTime.UnixEpoch);

        // Assert
        Assert.Equal(string.Empty, result.UserEmail);
        Assert.Equal(missingBanningActor ? null : actor.Id, result.BannedByUserId);
        Assert.Equal(missingBanningActor ? null : actor.UserName, result.BannedByUserName);
        Assert.Equal(missingBanningActor ? actor.Id : null, result.UnbannedByUserId);
        Assert.Equal(missingBanningActor ? actor.UserName : null, result.UnbannedByUserName);
        Assert.Equal(missingBanningActor ? null : actor.Email, result.BannedByEmail);
        Assert.Equal(missingBanningActor ? actor.Email : null, result.UnbannedByEmail);
        Assert.Null(result.BannedUntil);
        Assert.Null(result.UnbannedAt);
        Assert.Null(result.UnbanReason);
        Assert.True(result.IsActive);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void ToResponse_OnTemporaryEnd_UsesStrictSuppliedEvaluationTime(int endOffsetTicks, bool expected)
    {
        // Arrange
        var evaluation = DateTime.UnixEpoch;
        var ban = new UserBan
        {
            User = new User(),
            BannedUntil = evaluation.AddTicks(endOffsetTicks),
        };

        // Act
        var result = ban.ToResponse(evaluation);

        // Assert
        Assert.Equal(expected, result.IsActive);
        Assert.Null(result.UnbannedAt);
        Assert.Null(result.UnbannedByUserId);
        Assert.Null(result.UnbanReason);
    }
}
