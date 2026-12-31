using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Campaigns;

public sealed class CampaignHistoryPersistenceTests : IntegrationTestBase
{
    [Fact]
    public async Task Restart_OnSavedCampaign_PreservesHistoryAndSession()
    {
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        await using var db = Environment.CreateDbContext();
        var game = new Game { Name = "Catalog game", CreatedAt = DateTime.UnixEpoch };
        db.Games.Add(game);
        await db.SaveChangesAsync();
        using var response = await client.PostAsJsonAsync("/api/campaigns", new CreateCampaignRequest
        {
            Name = "Campaign",
            GameId = game.Id,
            IsOneshot = true,
        });
        response.EnsureSuccessStatusCode();
        var campaign = await response.Content.ReadFromJsonAsync<CampaignResponse>();
        Assert.NotNull(campaign);
        await Environment.RestartAsync();
        using var restarted = await Environment.CreateAuthenticatedClientAsync("User");
        var history = await restarted.GetFromJsonAsync<PagedResponse<CampaignHistoryItem>>($"/api/campaigns/{campaign.Id}/history");
        Assert.NotNull(history);
        Assert.Equal(3, history.TotalCount);
        Assert.Contains(history.Items, item => item.Kind == "CampaignCreated" && item.Context.InitialIsOneshot == true);
        Assert.Single(await db.CampaignSessions.AsNoTracking().Where(session => session.CampaignId == campaign.Id).ToListAsync());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
