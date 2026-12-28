using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Business.Models.Campaign;
using Unrolld.Business.Models.Common;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Campaigns;

public sealed class CampaignHistoryUpgradeTests : IntegrationTestBase
{
    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = db => db.GetService<IMigrator>().MigrateAsync("20261227210349_AddCampaigns");
    }

    [Fact]
    public async Task Startup_OnPreviousCampaignSchema_AllowsCreationAndHistoryReads()
    {
        using var client = await Environment.CreateAuthenticatedClientAsync("User");
        await using var db = Environment.CreateDbContext();
        var game = new Game { Id = Guid.NewGuid(), Name = "Catalog game", CreatedAt = DateTime.UnixEpoch };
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
        var history = await client.GetFromJsonAsync<PagedResponse<CampaignHistoryItem>>($"/api/campaigns/{campaign.Id}/history");
        Assert.NotNull(history);
        Assert.Equal(3, history.TotalCount);
        Assert.Contains(history.Items, item => item.Kind == "CampaignCreated" && item.Context.InitialIsOneshot == true);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
