using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Game;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Constants;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class UserWishlistTests : IntegrationTestBase
{
    private const string Wishlist = "/api/users/me/wishlist";
    private const string Favorites = "/api/users/me/favorites";
    private readonly SaveProbe save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(save);

    [Fact]
    public async Task Wishlist_OnConcurrentAddsAndOwnerRemoval_KeepsSelectionsIndependent()
    {
        var actor = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var game = await AddGameAsync();
        await AssertCountsAsync(reader, game, 0, 0);
        using var favorite = await owner.PostAsJsonAsync(Favorites, new AddUserFavoriteGameRequest { GameId = game });
        Assert.Equal(HttpStatusCode.Created, favorite.StatusCode);
        await AssertCountsAsync(reader, game, 1, 0);
        using var invalid = await owner.PostAsJsonAsync(Wishlist, new AddUserWishlistGameRequest());
        var gate = new AsyncGate(2);
        var arrivals = 0;
        save.BeforeSave = db => db.ChangeTracker.Entries<User>().Any() && Interlocked.Increment(ref arrivals) <= 2
            ? gate.EnterAsync() : Task.CompletedTask;

        var first = AddAsync(owner, game);
        var second = AddAsync(owner, game);
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        using var left = await first;
        using var right = await second;
        using var otherRemoval = await reader.DeleteAsync($"{Wishlist}/{game}");

        HttpResponseMessage[] results = [left, right];
        Assert.Empty(await Assert.Single(results, result => result.StatusCode == HttpStatusCode.Created).Content.ReadAsByteArrayAsync());
        await HttpAssert.ProblemAsync(Assert.Single(results, result => result.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        await HttpAssert.ProblemAsync(otherRemoval, HttpStatusCode.NotFound);
        await AssertCountsAsync(reader, game, 1, 1);
        await using (var db = Environment.CreateDbContext())
        {
            var entry = await db.UserWishlistGames.AsNoTracking().SingleAsync();
            Assert.Equal((actor.Id, game), (entry.UserId, entry.GameId));
        }

        using var otherAddition = await AddAsync(reader, game);
        Assert.Equal(HttpStatusCode.Created, otherAddition.StatusCode);
        await AssertCountsAsync(reader, game, 1, 2);
        using var removeFavorite = await owner.DeleteAsync($"{Favorites}/{game}");
        Assert.Equal(HttpStatusCode.NoContent, removeFavorite.StatusCode);
        await AssertCountsAsync(reader, game, 0, 2);
        using var removeWishlist = await owner.DeleteAsync($"{Wishlist}/{game}");
        Assert.Equal(HttpStatusCode.NoContent, removeWishlist.StatusCode);
        var profile = await reader.GetFromJsonAsync<UserProfileResponse>($"/api/users/{actor.Id}");
        Assert.Empty(Assert.IsType<UserProfileResponse>(profile).Wishlist);
        await AssertCountsAsync(reader, game, 0, 1);
    }

    [Fact]
    public async Task Wishlist_OnGameAndAccountVisibilityChanges_RestoresOrRemovesSelections()
    {
        var actor = await Environment.CreateActorAsync("User");
        using var owner = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        var active = await AddGameAsync();
        var hidden = await AddGameAsync();
        foreach (var game in new[] { active, hidden })
        {
            using var wishlist = await AddAsync(owner, game);
            using var favorite = await owner.PostAsJsonAsync(Favorites, new AddUserFavoriteGameRequest { GameId = game });
            Assert.Equal(HttpStatusCode.Created, wishlist.StatusCode);
            Assert.Equal(HttpStatusCode.Created, favorite.StatusCode);
        }

        using var hide = await staff.DeleteAsync($"/api/games/{hidden}");
        Assert.Equal(HttpStatusCode.NoContent, hide.StatusCode);
        var profile = Assert.IsType<UserProfileResponse>(await staff.GetFromJsonAsync<UserProfileResponse>($"/api/users/{actor.Id}"));
        Assert.Equal(active, Assert.Single(profile.Wishlist).GameId);
        using var hiddenAdd = await AddAsync(owner, hidden);
        using var hiddenRemove = await owner.DeleteAsync($"{Wishlist}/{hidden}");
        await HttpAssert.ProblemAsync(hiddenAdd, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(hiddenRemove, HttpStatusCode.NotFound);
        var recovery = Assert.IsType<PagedResponse<JsonElement>>(await staff.GetFromJsonAsync<PagedResponse<JsonElement>>("/api/games?State=All"));
        var deletedItem = Assert.Single(recovery.Items, item => item.GetProperty("id").GetInt64() == hidden);
        Assert.False(deletedItem.TryGetProperty("favoriteCount", out _));
        Assert.False(deletedItem.TryGetProperty("wishlistCount", out _));
        var activeItem = Assert.Single(recovery.Items, item => item.GetProperty("id").GetInt64() == active);
        Assert.Equal((1L, 1L), (activeItem.GetProperty("favoriteCount").GetInt64(), activeItem.GetProperty("wishlistCount").GetInt64()));

        using var restore = await staff.PostAsync($"/api/games/{hidden}/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        var restored = Assert.IsType<UserProfileResponse>(await staff.GetFromJsonAsync<UserProfileResponse>($"/api/users/{actor.Id}"));
        Assert.Equal([hidden, active], restored.Wishlist.Select(item => item.GameId));
        await AssertCountsAsync(staff, hidden, 1, 1);
        using var hideAgain = await staff.DeleteAsync($"/api/games/{hidden}");
        Assert.Equal(HttpStatusCode.NoContent, hideAgain.StatusCode);

        using var ban = await staff.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = actor.Id, Reason = "test" });
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        using var bannedProfile = await staff.GetAsync($"/api/users/{actor.Id}");
        await HttpAssert.ProblemAsync(bannedProfile, HttpStatusCode.NotFound);
        await AssertCountsAsync(staff, active, 1, 1);
        using var lift = await staff.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = actor.Id, UnbanReason = "test" });
        Assert.Equal(HttpStatusCode.NoContent, lift.StatusCode);
        var lifted = Assert.IsType<UserProfileResponse>(await staff.GetFromJsonAsync<UserProfileResponse>($"/api/users/{actor.Id}"));
        Assert.Equal(active, Assert.Single(lifted.Wishlist).GameId);

        using var deletion = await staff.DeleteAsync($"/api/users/{actor.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        await AssertCountsAsync(staff, active, 0, 0);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.UserWishlistGames.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AnyAsync());
        Assert.False(await db.UserFavoriteGames.IgnoreQueryFilters([QueryFilterNames.SoftDelete]).AnyAsync());
    }

    [Fact]
    public async Task Catalog_OnProfileFilters_OrdersVisibleSelectionsBeforePaging()
    {
        var owner = await Environment.CreateActorAsync("User");
        using var reader = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var first = await AddGameAsync();
        var second = await AddGameAsync();
        var third = await AddGameAsync();
        await using var db = Environment.CreateDbContext();
        db.UserFavoriteGames.AddRange(new[] { first, second, third }.Select(id => new UserFavoriteGame
        {
            UserId = owner.Id,
            GameId = id,
            AddedAt = DateTime.UnixEpoch.AddDays(id == first ? 0 : 1),
        }));
        db.UserWishlistGames.Add(new UserWishlistGame { UserId = owner.Id, GameId = first, AddedAt = DateTime.UnixEpoch });
        await db.SaveChangesAsync();

        var favorites = $"/api/games?favoriteUserId={owner.Id}&sortBy=AddedAt";
        var wishlist = $"/api/games?wishlistUserId={owner.Id}&sortBy=AddedAt";
        var page = await reader.GetFromJsonAsync<PagedResponse<GameResponse>>(favorites + "&sortDirection=Desc&pageSize=2&name=am");
        Assert.Equal(3, page!.TotalCount);
        Assert.Equal([second, third], page.Items.Select(game => game.Id));
        var ascending = await reader.GetFromJsonAsync<PagedResponse<GameResponse>>(favorites + "&sortDirection=Asc");
        Assert.Equal([first, second, third], ascending!.Items.Select(game => game.Id));
        Assert.Equal(first, Assert.Single((await reader.GetFromJsonAsync<PagedResponse<GameResponse>>(wishlist))!.Items).Id);
        foreach (var query in new[] { "sortBy=AddedAt", "favoriteUserId=0", "favoriteUserId=1&wishlistUserId=1", "state=All&wishlistUserId=1" })
        {
            using var response = await reader.GetAsync("/api/games?" + query);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        }

        db.UserBans.Add(new UserBan { UserId = owner.Id, Reason = "Test", BannedAt = DateTime.UnixEpoch });
        await db.SaveChangesAsync();
        Assert.Empty((await reader.GetFromJsonAsync<PagedResponse<GameResponse>>(favorites))!.Items);
        Assert.Empty((await reader.GetFromJsonAsync<PagedResponse<GameResponse>>(wishlist))!.Items);
    }

    private async Task<long> AddGameAsync()
    {
        var game = new Game { Name = "Game", CreatedAt = DateTime.UnixEpoch };
        await using var db = Environment.CreateDbContext();
        db.Games.Add(game);
        await db.SaveChangesAsync();
        return game.Id;
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, long game) =>
        client.PostAsJsonAsync(Wishlist, new AddUserWishlistGameRequest { GameId = game });

    private static async Task AssertCountsAsync(HttpClient client, long game, long favorites, long wishlist)
    {
        var detail = Assert.IsType<GameDetailResponse>(await client.GetFromJsonAsync<GameDetailResponse>($"/api/games/{game}"));
        Assert.Equal(((long?)favorites, (long?)wishlist), (detail.FavoriteCount, detail.WishlistCount));
    }
}
