using Unrolld.Business.Mappers;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class CampaignMapperTests
{
    [Fact]
    public void ToResponse_OnCampaign_MapsSummaryFields()
    {
        // Arrange
        var campaign = new Campaign
        {
            Id = Guid.NewGuid(),
            Name = "Campaign",
            GameId = Guid.NewGuid(),
            IsOneshot = true,
            Status = CampaignStatus.Ongoing,
            CreatedAt = DateTime.UnixEpoch,
        };

        // Act
        var result = campaign.ToResponse();

        // Assert
        Assert.Equal(campaign.Id, result.Id);
        Assert.Equal(campaign.Name, result.Name);
        Assert.Equal(campaign.GameId, result.GameId);
        Assert.True(result.IsOneshot);
        Assert.Equal("Ongoing", result.Status);
        Assert.Equal(campaign.CreatedAt, result.CreatedAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToDetailResponse_OnNoCurrentMaster_MapsAvailabilityAndEmptyCollections(bool hasEndedMaster)
    {
        // Arrange
        var campaign = new Campaign { Id = Guid.NewGuid(), Name = "Campaign", CreatorUserId = "creator" };
        if (hasEndedMaster)
            campaign.MasterAssignments.Add(new CampaignMasterAssignment { UserId = "former-master", EndedAt = DateTime.UnixEpoch });

        // Act
        var result = campaign.ToDetailResponse(isGameAvailable: false);

        // Assert
        Assert.Equal(campaign.Id, result.Id);
        Assert.Equal(campaign.Name, result.Name);
        Assert.Equal(campaign.CreatorUserId, result.CreatorUserId);
        Assert.False(result.IsGameAvailable);
        Assert.Null(result.MasterUserId);
        Assert.Empty(result.Participants);
        Assert.Empty(result.Completions);
        Assert.Equal(hasEndedMaster ? 1 : 0, result.MasterAssignments.Count);
    }

    [Fact]
    public void ToDetailResponse_OnEqualHistoryDates_OrdersByTimestampThenId()
    {
        // Arrange
        var day = new DateOnly(2025, 1, 1);
        var earlier = new DateTime(2025, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var later = earlier.AddHours(1);
        var id1 = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var id2 = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var id3 = Guid.Parse("00000000-0000-0000-0000-000000000003");
        (Guid Id, DateTime Timestamp)[] history = [(id1, later), (id3, earlier), (id2, earlier)];
        var participant = new CampaignParticipant { Id = id1, UserId = "player" };
        var campaign = new Campaign { CreatorUserId = "creator", Participants = { participant } };
        foreach (var entry in history)
        {
            participant.Periods.Add(new CampaignParticipationPeriod
            {
                Id = entry.Id,
                StartedOn = day,
                StartedAt = entry.Timestamp,
            });
            campaign.MasterAssignments.Add(new CampaignMasterAssignment
            {
                Id = entry.Id,
                UserId = "former-master",
                StartedOn = day,
                StartedAt = entry.Timestamp,
                EndedOn = day,
                EndedAt = later.AddHours(1),
            });
            campaign.Completions.Add(new CampaignCompletion
            {
                Id = entry.Id,
                ActorUserId = "actor",
                CompletedOn = day,
                RecordedAt = entry.Timestamp,
            });
        }
        Guid[] expected = [id2, id3, id1];

        // Act
        var result = campaign.ToDetailResponse(isGameAvailable: true);

        // Assert
        Assert.Equal(expected, Assert.Single(result.Participants).Periods.Select(period => period.Id));
        Assert.Equal(expected, result.MasterAssignments.Select(assignment => assignment.Id));
        Assert.Equal(expected, result.Completions.Select(completion => completion.Id));
    }

    [Fact]
    public void ToDetailResponse_OnPopulatedHistory_MapsOrderedCollectionsAndCurrentMaster()
    {
        // Arrange
        var day = new DateOnly(2025, 1, 1);
        var earlier = DateTime.UnixEpoch;
        var later = earlier.AddDays(1);
        var firstPeriod = new CampaignParticipationPeriod
        {
            Id = Guid.NewGuid(),
            StartedOn = day,
            StartedAt = earlier,
            EndedOn = day.AddDays(1),
            EndedAt = later,
        };
        var secondPeriod = new CampaignParticipationPeriod
        {
            Id = Guid.NewGuid(),
            StartedOn = day.AddDays(1),
            StartedAt = later,
        };
        var firstParticipant = new CampaignParticipant
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            UserId = "player",
            Periods = { secondPeriod, firstPeriod },
        };
        var secondParticipant = new CampaignParticipant
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000002"),
            UserId = "other-player",
        };
        var formerMaster = new CampaignMasterAssignment
        {
            Id = Guid.NewGuid(),
            UserId = "former-master",
            StartedOn = day,
            StartedAt = earlier,
            EndedOn = day.AddDays(1),
            EndedAt = later,
        };
        var currentMaster = new CampaignMasterAssignment
        {
            Id = Guid.NewGuid(),
            UserId = "current-master",
            StartedOn = day.AddDays(1),
            StartedAt = later,
        };
        var firstCompletion = new CampaignCompletion
        {
            Id = Guid.NewGuid(),
            ActorUserId = "first-actor",
            CompletedOn = day,
            RecordedAt = earlier,
        };
        var secondCompletion = new CampaignCompletion
        {
            Id = Guid.NewGuid(),
            ActorUserId = "second-actor",
            CompletedOn = day.AddDays(1),
            RecordedAt = later,
        };
        var campaign = new Campaign
        {
            CreatorUserId = "creator",
            Participants = { secondParticipant, firstParticipant },
            MasterAssignments = { currentMaster, formerMaster },
            Completions = { secondCompletion, firstCompletion },
        };

        // Act
        var result = campaign.ToDetailResponse(isGameAvailable: true);

        // Assert
        Assert.True(result.IsGameAvailable);
        Assert.Equal("creator", result.CreatorUserId);
        Assert.Equal(currentMaster.UserId, result.MasterUserId);
        Assert.Collection(result.Participants,
            participant =>
            {
                Assert.Equal((firstParticipant.Id, firstParticipant.UserId), (participant.Id, participant.UserId));
                Assert.Collection(participant.Periods,
                    period => Assert.Equal((firstPeriod.Id, day, earlier, firstPeriod.EndedOn, firstPeriod.EndedAt),
                        (period.Id, period.StartedOn, period.StartedAt, period.EndedOn, period.EndedAt)),
                    period => Assert.Equal((secondPeriod.Id, secondPeriod.StartedOn, later, (DateOnly?)null, (DateTime?)null),
                        (period.Id, period.StartedOn, period.StartedAt, period.EndedOn, period.EndedAt)));
            },
            participant =>
            {
                Assert.Equal((secondParticipant.Id, secondParticipant.UserId), (participant.Id, participant.UserId));
                Assert.Empty(participant.Periods);
            });
        Assert.Collection(result.MasterAssignments,
            assignment => Assert.Equal((formerMaster.Id, formerMaster.UserId, day, earlier, formerMaster.EndedOn, formerMaster.EndedAt),
                (assignment.Id, assignment.UserId, assignment.StartedOn, assignment.StartedAt, assignment.EndedOn, assignment.EndedAt)),
            assignment => Assert.Equal((currentMaster.Id, currentMaster.UserId, currentMaster.StartedOn, later, (DateOnly?)null, (DateTime?)null),
                (assignment.Id, assignment.UserId, assignment.StartedOn, assignment.StartedAt, assignment.EndedOn, assignment.EndedAt)));
        Assert.Collection(result.Completions,
            completion => Assert.Equal((firstCompletion.Id, day, earlier, firstCompletion.ActorUserId),
                (completion.Id, completion.CompletedOn, completion.RecordedAt, completion.ActorUserId)),
            completion => Assert.Equal((secondCompletion.Id, secondCompletion.CompletedOn, later, secondCompletion.ActorUserId),
                (completion.Id, completion.CompletedOn, completion.RecordedAt, completion.ActorUserId)));
    }
}
