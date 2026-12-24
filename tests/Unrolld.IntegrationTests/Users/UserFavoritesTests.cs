using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class UserFavoritesTests : IntegrationTestBase
{
    private const string Favorites = "/api/users/me/favorites";
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Fact]
    public async Task GetProfile_OnVisibleFavorites_ReturnsCompleteOrderedListToOwnerAndReader()
    {
        var owner = await Environment.CreateActorAsync("User", "Moderator");
        using var ownerClient = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var games = Enumerable.Range(1, 21).Select(index => new GameSystem
        {
            Id = new Guid(index, 0, 0, new byte[8]),
            Name = "Original",
            CreatedAt = DateTime.UnixEpoch,
        }).ToArray();
        var logo = Guid.NewGuid();
        await using (var db = Environment.CreateDbContext())
        {
            db.GameSystems.AddRange(games);
            db.UserFavoriteGameSystems.AddRange(games.Select(game => new UserFavoriteGameSystem
            {
                UserId = owner.Id,
                GameSystemId = game.Id,
                AddedAt = game == games[^1] ? DateTime.UnixEpoch.AddDays(1) : DateTime.UnixEpoch,
            }));
            db.UserProfileLinks.Add(new UserProfileLink { Id = Guid.NewGuid(), UserId = owner.Id, Label = "Profile", Url = "https://example.test" });
            await db.SaveChangesAsync();
            db.StoredFiles.Add(new StoredFile
            {
                Id = logo,
                Kind = StoredFileKind.Picture,
                UploaderId = owner.Id,
                BlobKey = Guid.NewGuid(),
                FileName = "logo.png",
                MediaType = "image/png",
                Size = 42,
                CreatedAt = DateTime.UnixEpoch,
            });
            games[^1].Name = "Renamed";
            games[^1].LogoId = logo;
            await db.SaveChangesAsync();
        }

        using var ownerResponse = await ownerClient.GetAsync($"/api/users/{owner.Id}");
        using var readerResponse = await reader.GetAsync($"/api/users/{owner.Id}");

        Assert.Equal(HttpStatusCode.OK, ownerResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, readerResponse.StatusCode);
        Assert.True(readerResponse.Headers.CacheControl?.Private);
        Assert.True(readerResponse.Headers.CacheControl?.NoStore);
        using var ownJson = JsonDocument.Parse(await ownerResponse.Content.ReadAsStringAsync());
        using var readerJson = JsonDocument.Parse(await readerResponse.Content.ReadAsStringAsync());
        var favorites = readerJson.RootElement.GetProperty("favorites");
        Assert.True(JsonElement.DeepEquals(ownJson.RootElement.GetProperty("favorites"), favorites));
        Assert.Equal(games.Take(20).Prepend(games[^1]).Select(game => game.Id),
            favorites.EnumerateArray().Select(favorite => favorite.GetProperty("gameSystemId").GetGuid()));
        Assert.Equal(["gameSystemId", "logoId", "name"], favorites[0].EnumerateObject()
            .Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Renamed", favorites[0].GetProperty("name").GetString());
        Assert.Equal(logo, favorites[0].GetProperty("logoId").GetGuid());
        Assert.Equal(JsonValueKind.Null, favorites[1].GetProperty("logoId").ValueKind);
        Assert.Single(readerJson.RootElement.GetProperty("links").EnumerateArray());
        Assert.Equal(2, readerJson.RootElement.GetProperty("roles").GetArrayLength());
        using var ordinary = JsonDocument.Parse(await reader.GetStringAsync("/api/users"));
        using var staff = JsonDocument.Parse(await ownerClient.GetStringAsync($"/api/users/staff?id={owner.Id}"));
        Assert.All(ordinary.RootElement.GetProperty("items").EnumerateArray(), item => Assert.False(item.TryGetProperty("favorites", out _)));
        Assert.False(Assert.Single(staff.RootElement.GetProperty("items").EnumerateArray()).TryGetProperty("favorites", out _));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    public async Task Favorites_OnUnpermittedCaller_DoesNotExposeOrChangeFavorites(string? role, HttpStatusCode status)
    {
        var owner = await Environment.CreateActorAsync("User");
        var game = await AddGameAsync();
        using var client = await Environment.CreateRoleClientAsync(role);

        using var profile = await client.GetAsync($"/api/users/{owner.Id}");
        using var write = await AddAsync(client, game);

        await HttpAssert.ProblemAsync(profile, status);
        await HttpAssert.ProblemAsync(write, status);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.UserFavoriteGameSystems.AnyAsync());
    }

    [Fact]
    public async Task WriteFavorites_OnConcurrentDuplicateAndOtherChanges_ChangesOnlySelectedFavorites()
    {
        var owner = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        var firstGame = await AddGameAsync();
        var secondGame = await AddGameAsync();
        var gate = new AsyncGate(2);
        var arrivals = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUser>().Any() && Interlocked.Increment(ref arrivals) <= 2
            ? gate.EnterAsync() : Task.CompletedTask;

        var first = AddAsync(client, firstGame);
        var duplicate = AddAsync(client, firstGame);
        try
        {
            await gate.Arrived;
        }
        finally
        {
            gate.Release();
        }
        using var left = await first;
        using var right = await duplicate;
        using var invalid = await client.PostAsJsonAsync(Favorites, new AddUserFavoriteGameSystemRequest());
        using var second = await AddAsync(client, secondGame);
        using var removal = await client.DeleteAsync($"{Favorites}/{firstGame}");
        using var repeated = await client.DeleteAsync($"{Favorites}/{firstGame}");

        HttpResponseMessage[] results = [left, right];
        var created = Assert.Single(results, result => result.StatusCode == HttpStatusCode.Created);
        Assert.Empty(await created.Content.ReadAsByteArrayAsync());
        await HttpAssert.ProblemAsync(Assert.Single(results, result => result.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removal.StatusCode);
        await HttpAssert.ProblemAsync(repeated, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        var saved = await db.UserFavoriteGameSystems.AsNoTracking().SingleAsync();
        Assert.Equal((owner.Id, secondGame), (saved.UserId, saved.GameSystemId));
    }

    [Fact]
    public async Task Favorites_OnGameDeletionAndRestoration_HidesAndRestoresOriginalSelection()
    {
        var owner = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        var game = await AddGameAsync();
        using var first = await AddAsync(client, game);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        await using var db = Environment.CreateDbContext();
        var original = await db.UserFavoriteGameSystems.AsNoTracking().SingleAsync();

        using var delete = await staff.DeleteAsync($"/api/game-systems/{game}");
        var hidden = await client.GetFromJsonAsync<UserProfileResponse>($"/api/users/{owner.Id}");
        using var hiddenAdd = await AddAsync(client, game);
        using var hiddenRemove = await client.DeleteAsync($"{Favorites}/{game}");
        using var restore = await staff.PostAsync($"/api/game-systems/{game}/restore", null);
        var restored = await client.GetFromJsonAsync<UserProfileResponse>($"/api/users/{owner.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.NotNull(hidden);
        Assert.Empty(hidden.Favorites);
        await HttpAssert.ProblemAsync(hiddenAdd, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(hiddenRemove, HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        Assert.NotNull(restored);
        Assert.Equal(game, Assert.Single(restored.Favorites).GameSystemId);
        Assert.Equal(original.AddedAt, (await db.UserFavoriteGameSystems.AsNoTracking().SingleAsync()).AddedAt);
    }

    [Fact]
    public async Task AddFavorite_OnCatalogDeletionAfterLookup_RollsBackTheChange()
    {
        using var owner = await Environment.CreateAuthenticatedClientAsync("User");
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        var game = await AddGameAsync();
        var gate = new AsyncGate();
        _save.BeforeSave = db => db.ChangeTracker.Entries<UserFavoriteGameSystem>().Any() ? gate.EnterAsync() : Task.CompletedTask;

        var add = AddAsync(owner, game);
        try
        {
            await gate.Arrived;
            using var deletion = await staff.DeleteAsync($"/api/game-systems/{game}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await add;

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.UserFavoriteGameSystems.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AnyAsync());
    }

    [Fact]
    public async Task DeleteAccount_OnConcurrentFavoriteWrite_RemovesVisibleAndHiddenFavorites()
    {
        var owner = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var visibleGame = await AddGameAsync();
        var hiddenGame = await AddGameAsync();
        var racingGame = await AddGameAsync();
        using var visible = await AddAsync(client, visibleGame);
        using var hidden = await AddAsync(client, hiddenGame);
        Assert.Equal(HttpStatusCode.Created, visible.StatusCode);
        Assert.Equal(HttpStatusCode.Created, hidden.StatusCode);
        using var otherFavorite = await AddAsync(admin, visibleGame);
        Assert.Equal(HttpStatusCode.Created, otherFavorite.StatusCode);
        using var hide = await admin.DeleteAsync($"/api/game-systems/{hiddenGame}");
        Assert.Equal(HttpStatusCode.NoContent, hide.StatusCode);
        using var ban = await admin.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = owner.Id, Reason = "test" });
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        using var bannedProfile = await admin.GetAsync($"/api/users/{owner.Id}");
        await HttpAssert.ProblemAsync(bannedProfile, HttpStatusCode.NotFound);
        using var lift = await admin.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = owner.Id, UnbanReason = "test" });
        Assert.Equal(HttpStatusCode.NoContent, lift.StatusCode);
        var lifted = await admin.GetFromJsonAsync<UserProfileResponse>($"/api/users/{owner.Id}");
        Assert.NotNull(lifted);
        Assert.Equal(visibleGame, Assert.Single(lifted.Favorites).GameSystemId);
        using var renewed = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        var gate = new AsyncGate();
        var armed = 1;
        _save.BeforeSave = db => db.ChangeTracker.Entries<AppUser>().Any(entry => entry.Entity.Id == owner.Id)
            && Interlocked.Exchange(ref armed, 0) == 1 ? gate.EnterAsync() : Task.CompletedTask;

        var add = AddAsync(renewed, racingGame);
        try
        {
            await gate.Arrived;
            using var deletion = await admin.DeleteAsync($"/api/users/{owner.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var response = await add;

        await HttpAssert.ProblemAsync(response, HttpStatusCode.Unauthorized);
        using var deletedProfile = await admin.GetAsync($"/api/users/{owner.Id}");
        await HttpAssert.ProblemAsync(deletedProfile, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        var remaining = await db.UserFavoriteGameSystems.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().SingleAsync();
        Assert.NotEqual(owner.Id, remaining.UserId);
        Assert.Equal(visibleGame, remaining.GameSystemId);
    }

    private async Task<Guid> AddGameAsync()
    {
        var game = new GameSystem { Id = Guid.NewGuid(), Name = "Same name", CreatedAt = DateTime.UnixEpoch };
        await using var db = Environment.CreateDbContext();
        db.GameSystems.Add(game);
        await db.SaveChangesAsync();
        return game.Id;
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, Guid game) =>
        client.PostAsJsonAsync(Favorites, new AddUserFavoriteGameSystemRequest { GameSystemId = game });
}
