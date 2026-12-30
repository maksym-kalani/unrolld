using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Bans;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Business.Models.Users;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Users;

public sealed class UserFollowsTests : IntegrationTestBase
{
    private const string FollowWrites = "/api/users/me/following";
    private const string Directory = "/api/users";
    private const string Following = Directory + "?following=true";
    private const string Followers = Directory + "?followers=true";
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.Interceptors.Add(_save);

    [Fact]
    public async Task Follow_OnVisibleAccount_CreatesOneDirectedFollowAndPrivateNotification()
    {
        var follower = await Environment.CreateActorAsync("User");
        var target = await Environment.CreateActorAsync("User");
        using var followerClient = Environment.CreateBearerClient(await Environment.LoginAsync(follower));
        using var targetClient = Environment.CreateBearerClient(await Environment.LoginAsync(target));
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");

        Assert.False((await ProfileAsync(followerClient, target.Id)).IsFollowing);
        using var created = await FollowAsync(followerClient, target.Id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Empty(await created.Content.ReadAsByteArrayAsync());
        await using (var db = Environment.CreateDbContext())
        {
            var follow = await db.UserFollows.AsNoTracking().SingleAsync();
            Assert.Equal((follower.Id, target.Id), (follow.FollowerId, follow.FollowedId));
        }
        Assert.True((await ProfileAsync(followerClient, target.Id)).IsFollowing);
        Assert.False((await ProfileAsync(staff, target.Id)).IsFollowing);
        Assert.False((await ProfileAsync(targetClient, follower.Id)).IsFollowing);

        using var inbox = JsonDocument.Parse(await targetClient.GetStringAsync("/api/notifications"));
        var notification = Assert.Single(inbox.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("NewFollower", notification.GetProperty("kind").GetString());
        Assert.False(notification.GetProperty("isSeen").GetBoolean());
        var context = Assert.Single(notification.GetProperty("context").EnumerateObject());
        Assert.Equal("actorUserId", context.Name);
        Assert.Equal(follower.Id, context.Value.GetInt64());
        var actor = notification.GetProperty("actor");
        Assert.Equal(follower.Id, actor.GetProperty("id").GetInt64());
        Assert.Equal(follower.UserName, actor.GetProperty("userName").GetString());
        Assert.Equal(["id", "profilePictureId", "userName"], actor.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(notification.GetProperty("createdAt").GetDateTime(), notification.GetProperty("createdAtLocal").GetDateTimeOffset().UtcDateTime);
        Assert.Equal(follower.Id, (await ProfileAsync(targetClient, follower.Id)).Id);
        Assert.Empty((await staff.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications"))!.Items);

        var id = notification.GetProperty("id").GetInt64();
        using var seen = await targetClient.PostAsJsonAsync("/api/notifications/seen",
            new MarkNotificationsAsSeenRequest { NotificationIds = [id] });
        Assert.Equal(HttpStatusCode.NoContent, seen.StatusCode);
        Assert.Empty((await targetClient.GetFromJsonAsync<PagedResponse<NotificationResponse>>("/api/notifications"))!.Items);

        using var reverse = await FollowAsync(targetClient, follower.Id);
        Assert.Equal(HttpStatusCode.Created, reverse.StatusCode);
        using var removed = await followerClient.DeleteAsync($"{FollowWrites}/{target.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.False((await ProfileAsync(followerClient, target.Id)).IsFollowing);
        Assert.True((await ProfileAsync(targetClient, follower.Id)).IsFollowing);
        using var absent = await followerClient.DeleteAsync($"{FollowWrites}/{target.Id}");
        await HttpAssert.ProblemAsync(absent, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    public async Task Follows_OnUnpermittedCaller_DeniesAccess(string? role, HttpStatusCode expected)
    {
        var target = await Environment.CreateActorAsync("User");
        using var client = await Environment.CreateRoleClientAsync(role);

        using var create = await FollowAsync(client, target.Id);
        using var remove = await client.DeleteAsync($"{FollowWrites}/{target.Id}");
        using var following = await client.GetAsync(Following);
        using var followers = await client.GetAsync(Followers);

        foreach (var response in new[] { create, remove, following, followers })
            await HttpAssert.ProblemAsync(response, expected);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.UserFollows.ToListAsync());
        Assert.Empty(await db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task Follow_OnInvalidOrUnavailableTarget_RejectsWithoutAChange()
    {
        var actor = await Environment.CreateActorAsync("User");
        var banned = await Environment.CreateActorAsync("User");
        var deleted = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var ban = await admin.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = banned.Id, Reason = "test" });
        using var deletion = await admin.DeleteAsync($"/api/users/{deleted.Id}");
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);

        foreach (var invalid in new[] { 0L, -1L, actor.Id })
        {
            using var response = await FollowAsync(client, invalid);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        }
        var details = new List<string?>();
        foreach (var unavailable in new[] { long.MaxValue, banned.Id, deleted.Id })
        {
            using var response = await FollowAsync(client, unavailable);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            details.Add(problem.RootElement.GetProperty("detail").GetString());
        }

        Assert.Single(details.Distinct());
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.UserFollows.ToListAsync());
        Assert.Empty(await db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task Follow_OnConcurrentDuplicate_CreatesOneFollowAndOneNotification()
    {
        using var follower = await Environment.CreateAuthenticatedClientAsync("User");
        var target = await Environment.CreateActorAsync("User");
        var gate = new AsyncGate(2);
        var arrivals = 0;
        _save.BeforeSave = db => db.ChangeTracker.Entries<User>().Any() && Interlocked.Increment(ref arrivals) <= 2
            ? gate.EnterAsync() : Task.CompletedTask;

        var first = FollowAsync(follower, target.Id);
        var second = FollowAsync(follower, target.Id);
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
        HttpResponseMessage[] results = [left, right];
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Created);
        await HttpAssert.ProblemAsync(Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict);
        await using var db = Environment.CreateDbContext();
        Assert.Single(await db.UserFollows.ToListAsync());
        Assert.Single(await db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task Follow_OnFollowSaveFailure_RollsBackTheSavedNotification()
    {
        using var follower = await Environment.CreateAuthenticatedClientAsync("User");
        var target = await Environment.CreateActorAsync("User");
        _save.BeforeSave = db => db.ChangeTracker.Entries<UserFollow>().Any(entry => entry.State == EntityState.Added)
            ? throw new InvalidOperationException("injected-follow-save-failure") : Task.CompletedTask;

        using var response = await FollowAsync(follower, target.Id);

        await HttpAssert.ProblemAsync(response, HttpStatusCode.InternalServerError);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.UserFollows.ToListAsync());
        Assert.Empty(await db.Notifications.ToListAsync());
    }

    [Fact]
    public async Task Lists_OnModerationAndUnfollow_UseVisibleDirectedPairs()
    {
        var owner = await Environment.CreateActorAsync("User");
        var peer = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        using var peerClient = Environment.CreateBearerClient(await Environment.LoginAsync(peer));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var first = await FollowAsync(client, peer.Id);
        using var second = await FollowAsync(client, other.Id);
        using var reverse = await FollowAsync(peerClient, owner.Id);
        Assert.All(new[] { first, second, reverse }, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var orderedIds = new[] { (peer.Id, peer.UserName), (other.Id, other.UserName) }
            .OrderBy(user => user.UserName, StringComparer.Ordinal).Select(user => user.Id).ToArray();

        using var firstPage = await client.GetAsync($"{Following}&pageSize=1");
        Assert.Equal(HttpStatusCode.OK, firstPage.StatusCode);
        Assert.True(firstPage.Headers.CacheControl?.NoStore);
        using var pageJson = JsonDocument.Parse(await firstPage.Content.ReadAsStringAsync());
        Assert.Equal(2, pageJson.RootElement.GetProperty("totalCount").GetInt32());
        var item = Assert.Single(pageJson.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(orderedIds[0], item.GetProperty("id").GetInt64());
        Assert.Equal(["id", "profilePictureId", "userName"], item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(orderedIds[1], Assert.Single((await ListAsync(client, $"{Following}&page=2&pageSize=1")).Items).Id);
        var descending = await ListAsync(client, $"{Following}&sortBy=UserName&sortDirection=Desc&pageSize=1");
        Assert.Equal(orderedIds[1], Assert.Single(descending.Items).Id);
        Assert.Equal(peer.Id, Assert.Single((await ListAsync(client, Followers)).Items).Id);
        var mutual = await ListAsync(client, $"{Following}&followers=true");
        Assert.Equal(peer.Id, Assert.Single(mutual.Items).Id);
        var repeated = await ListAsync(client, $"{Following}&following=TRUE");
        Assert.Equal(orderedIds, repeated.Items.Select(user => user.Id));
        var outgoingOnly = await ListAsync(client, $"{Following}&followers=false");
        Assert.Equal(other.Id, Assert.Single(outgoingOnly.Items).Id);
        Assert.Empty((await ListAsync(client, $"{Directory}?following=false&id={peer.Id}")).Items);
        Assert.Equal(peer.Id, Assert.Single((await ListAsync(client, $"{Directory}?id={peer.Id}")).Items).Id);
        var searched = await ListAsync(client, $"{Following}&id={other.Id}&search={Uri.EscapeDataString(other.UserName)}");
        Assert.Equal(other.Id, Assert.Single(searched.Items).Id);
        var unrelated = await ListAsync(admin, $"{Following}&id={peer.Id}");
        Assert.Empty(unrelated.Items);
        Assert.Equal(0, unrelated.TotalCount);
        using var invalidPage = await client.GetAsync($"{Followers}&pageSize=101");
        await HttpAssert.ProblemAsync(invalidPage, HttpStatusCode.BadRequest);
        using var protectedFilter = await client.GetAsync($"{Directory}?following=&isBanned=false");
        await HttpAssert.ProblemAsync(protectedFilter, HttpStatusCode.Forbidden);

        using var ban = await admin.PostAsJsonAsync("/api/bans", new BanUserRequest { UserId = peer.Id, Reason = "test" });
        Assert.Equal(HttpStatusCode.NoContent, ban.StatusCode);
        Assert.Equal(1, (await ListAsync(client, Following)).TotalCount);
        Assert.Empty((await ListAsync(client, Followers)).Items);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(3, await db.UserFollows.CountAsync());
        using var remove = await client.DeleteAsync($"{FollowWrites}/{peer.Id}");
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        using var lift = await admin.PostAsJsonAsync("/api/bans/unban", new UnbanUserRequest { UserId = peer.Id });
        Assert.Equal(HttpStatusCode.NoContent, lift.StatusCode);
        var incomingOnly = await ListAsync(client, $"{Followers}&following=false");
        Assert.Equal(peer.Id, Assert.Single(incomingOnly.Items).Id);
        Assert.Equal(other.Id, Assert.Single((await ListAsync(client, Following)).Items).Id);
        using var again = await FollowAsync(client, peer.Id);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal(2, await db.Notifications.CountAsync(item => item.RecipientId == peer.Id && item.ActorUserId == owner.Id));
    }

    [Theory]
    [InlineData("following=", "following")]
    [InlineData("followers=%20", "followers")]
    [InlineData("following=%00true", "following")]
    [InlineData("following=true&following=false", "following")]
    [InlineData("followers=false&followers=true", "followers")]
    [InlineData("following=true&following=invalid", "following")]
    [InlineData("followers=true&request.followers=false", "followers")]
    public async Task Directory_OnInvalidFollowFilter_RejectsTheField(string query, string field)
    {
        using var client = await Environment.CreateAuthenticatedClientAsync("User");

        using var response = await client.GetAsync($"{Directory}?{query}");

        await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("errors").TryGetProperty(field, out var errors));
        Assert.Single(errors.EnumerateArray());
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Unauthorized)]
    [InlineData(false, HttpStatusCode.NotFound)]
    public async Task Follow_OnDeletionOfEitherParticipant_LeavesNoFollow(bool deleteFollower, HttpStatusCode expected)
    {
        var follower = await Environment.CreateActorAsync("User");
        var target = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        var deletedId = deleteFollower ? follower.Id : target.Id;
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(follower));
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using (var db = Environment.CreateDbContext())
        {
            db.UserFollows.AddRange(new UserFollow { FollowerId = other.Id, FollowedId = deletedId },
                new UserFollow { FollowerId = deletedId, FollowedId = other.Id });
            await db.SaveChangesAsync();
        }
        var gate = new AsyncGate();
        var armed = 1;
        _save.BeforeSave = db => db.ChangeTracker.Entries<User>().Any() && Interlocked.Exchange(ref armed, 0) == 1
            ? gate.EnterAsync() : Task.CompletedTask;

        var create = FollowAsync(client, target.Id);
        try
        {
            await gate.Arrived;
            using var deletion = await admin.DeleteAsync($"/api/users/{deletedId}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }
        using var result = await create;

        await HttpAssert.ProblemAsync(result, expected);
        await using var after = Environment.CreateDbContext();
        Assert.Empty(await after.UserFollows.ToListAsync());
        Assert.Empty(await after.Notifications.ToListAsync());
    }

    private static Task<HttpResponseMessage> FollowAsync(HttpClient client, long userId) =>
        client.PostAsJsonAsync(FollowWrites, new FollowUserRequest { UserId = userId });

    private static async Task<UserProfileResponse> ProfileAsync(HttpClient client, long id) =>
        (await client.GetFromJsonAsync<UserProfileResponse>($"/api/users/{id}"))!;

    private static async Task<PagedResponse<UserResponse>> ListAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<PagedResponse<UserResponse>>(path))!;
}
