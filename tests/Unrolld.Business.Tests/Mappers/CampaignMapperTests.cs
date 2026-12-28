using Unrolld.Business.Mappers;
using Unrolld.Business.Models.Campaign;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Mappers;

public sealed class CampaignMapperTests
{
    [Fact]
    public void ToResponse_OnCurrentCampaign_MapsCurrentFields()
    {
        var campaign = new Campaign
        {
            Id = Guid.NewGuid(),
            Name = "Campaign",
            GameId = Guid.NewGuid(),
            CreatorUserId = "creator",
            IsOneshot = true,
            Status = CampaignStatus.Ongoing,
            CreatedAt = DateTime.UnixEpoch,
        };

        var result = campaign.ToResponse("master", ["creator", "master"]);

        Assert.Equal(campaign.Id, result.Id);
        Assert.Equal(campaign.GameId, result.GameId);
        Assert.Equal(campaign.Name, result.Name);
        Assert.Equal(campaign.IsOneshot, result.IsOneshot);
        Assert.Equal("Ongoing", result.Status);
        Assert.Equal(campaign.CreatedAt, result.CreatedAt);
        Assert.Equal(campaign.CreatorUserId, result.CreatorUserId);
        Assert.Equal("master", result.MasterUserId);
        Assert.Equal<string>(["creator", "master"], result.UserIds);
    }

    [Theory]
    [InlineData(CampaignLifecycleChangeKind.Paused, "Ongoing", "Paused")]
    [InlineData(CampaignLifecycleChangeKind.Resumed, "Paused", "Ongoing")]
    [InlineData(CampaignLifecycleChangeKind.Reactivated, "Ended", "Ongoing")]
    public void ToResponse_OnLifecycleTransition_MapsStatusContext(CampaignLifecycleChangeKind kind, string previous, string next)
    {
        var row = new CampaignHistoryRow { ActorUserId = "actor", LifecycleKind = kind.ToString() };

        var result = row.ToResponse();

        Assert.Equal($"Campaign{kind}", result.Kind);
        Assert.Equal(previous, result.Context.PreviousStatus);
        Assert.Equal(next, result.Context.NewStatus);
        Assert.Null(result.Context.Cause);
        Assert.Null(result.Context.NewIsOneshot);
    }
}
