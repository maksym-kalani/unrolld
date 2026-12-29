using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Games;

public sealed class GameSelectionCountTests : IntegrationTestBase
{
    [Theory]
    [InlineData("favoritecount", "", 2, 4, 1, 3)]
    [InlineData("FavoriteCount", "Desc", 1, 3, 2, 4)]
    [InlineData("WishlistCount", "Asc", 3, 4, 2, 1)]
    [InlineData("WISHLISTCOUNT", "Desc", 1, 2, 3, 4)]
    public async Task Query_OnSelectionSort_OrdersMatchesBeforePaging(string field, string direction,
        int first, int second, int third, int fourth)
    {
        var owner = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        Game[] games =
        [
            NewGame("Match delta", "tag"),
            NewGame("Match alpha", "tag"),
            NewGame("Match bravo", "tag"),
            NewGame("Match charlie", "tag"),
            NewGame("Unrelated game", "tag"),
            NewGame("Match without tag", "other"),
        ];
        await using (var db = Environment.CreateDbContext())
        {
            db.Games.AddRange(games);
            db.UserFavoriteGames.AddRange(
                new UserFavoriteGame { Game = games[0], UserId = owner.Id, AddedAt = DateTime.UnixEpoch },
                new UserFavoriteGame { Game = games[2], UserId = other.Id, AddedAt = DateTime.UnixEpoch });
            db.UserWishlistGames.AddRange(
                new UserWishlistGame { Game = games[0], UserId = owner.Id, AddedAt = DateTime.UnixEpoch },
                new UserWishlistGame { Game = games[0], UserId = other.Id, AddedAt = DateTime.UnixEpoch },
                new UserWishlistGame { Game = games[1], UserId = other.Id, AddedAt = DateTime.UnixEpoch });
            await db.SaveChangesAsync();
        }
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        const string filter = "/api/games?Name=Match&Tags=tag";
        var directionQuery = direction.Length == 0 ? "" : $"&SortDirection={direction}";
        var query = $"{filter}&SortBy={field}{directionQuery}&PageSize=2";

        var pageOne = Assert.IsType<PagedResponse<JsonElement>>(await reader.GetFromJsonAsync<PagedResponse<JsonElement>>(query));
        var pageTwo = Assert.IsType<PagedResponse<JsonElement>>(await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"{query}&Page=2"));

        Assert.Equal((4, 4), (pageOne.TotalCount, pageTwo.TotalCount));
        int[] order = [first, second, third, fourth];
        var items = pageOne.Items.Concat(pageTwo.Items).ToArray();
        Assert.Equal(order.Select(index => games[index - 1].Id), items.Select(Id));
        (long Favorite, long Wishlist)[] counts = [(1, 2), (0, 1), (1, 0), (0, 0)];
        foreach (var (item, index) in items.Zip(order))
            Assert.Equal(counts[index - 1], (item.GetProperty("favoriteCount").GetInt64(), item.GetProperty("wishlistCount").GetInt64()));

        if (direction.Length == 0)
        {
            var defaultPage = Assert.IsType<PagedResponse<JsonElement>>(await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"{filter}&SortDirection=Desc"));
            Assert.Equal([games[1].Id, games[2].Id, games[3].Id, games[0].Id], defaultPage.Items.Select(Id));
            var ratingPage = Assert.IsType<PagedResponse<JsonElement>>(await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"{filter}&SortBy=RatingCount"));
            Assert.Equal(2L, ratingPage.Items[0].GetProperty("wishlistCount").GetInt64());
        }
    }

    [Fact]
    public async Task Write_OnCatalogCreateAndUpdate_OmitsSelectionCounts()
    {
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");

        using var create = await staff.PostAsJsonAsync("/api/games", new CreateGameRequest { Name = "Game" });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        using var update = await staff.PutAsJsonAsync($"/api/games/{Id(created)}", new UpdateGameRequest { Name = "Updated" });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();

        foreach (var item in new[] { created, updated })
        {
            Assert.False(item.TryGetProperty("favoriteCount", out _));
            Assert.False(item.TryGetProperty("wishlistCount", out _));
        }
    }

    private static long Id(JsonElement item) => item.GetProperty("id").GetInt64();

    private static Game NewGame(string name, string tag) => new()
    {
        Name = name,
        CreatedAt = DateTime.UnixEpoch,
        Tags = [new() { Value = tag }],
    };
}
