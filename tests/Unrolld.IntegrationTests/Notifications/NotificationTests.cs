using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.Notifications;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Notifications;

public sealed class NotificationTests : IntegrationTestBase
{
    private const string Route = "/api/notifications";
    private readonly NotificationClock _clock = new();
    private readonly SaveProbe _save = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.ConfigureServices = services => services.AddSingleton<TimeProvider>(_clock);
        Environment.Interceptors.Add(_save);
    }

    [Fact]
    public async Task Query_OnSeenAndUnseenRows_ReturnsOnlyIsSeenStatus()
    {
        // Arrange
        var recipient = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(recipient));
        var now = _clock.GetUtcNow().UtcDateTime;
        var seen = NewNotification(recipient.Id, now, now);
        var unseen = NewNotification(recipient.Id, now.AddMinutes(-1));
        await SeedAsync(seen, unseen);

        // Act
        using var response = await client.GetAsync(Route + "?filter=all");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = json.GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, items.Length);
        foreach (var item in items)
        {
            Assert.True(item.TryGetProperty("isSeen", out var status));
            Assert.Equal(item.GetProperty("id").GetGuid() == seen.Id, status.GetBoolean());
            Assert.False(item.TryGetProperty("isRead", out _));
            Assert.False(item.TryGetProperty("seenAt", out _));
            Assert.False(item.TryGetProperty("recipientId", out _));
        }
    }

    [Fact]
    public async Task MarkAsSeen_OnNewRoute_UpdatesSelectionAndUnseenCount()
    {
        // Arrange
        var recipient = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(recipient));
        var notification = NewNotification(recipient.Id, _clock.GetUtcNow().UtcDateTime);
        await SeedAsync(notification);

        // Act
        using var before = await client.GetAsync(Route + "/unseen-count");
        using var changed = await client.PostAsJsonAsync(Route + "/seen", new { notificationIds = new[] { notification.Id } });
        using var after = await client.GetAsync(Route + "/unseen-count");

        // Assert
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.True(before.Headers.CacheControl?.NoStore);
        Assert.Equal(1, (await before.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.Equal(0, (await after.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("count").GetInt32());
        await using var db = Environment.CreateDbContext();
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, (await db.Notifications.AsNoTracking().SingleAsync()).SeenAt);
    }

    [Fact]
    public async Task Endpoints_OnFormerRoutes_ReturnNotFoundWithoutChanges()
    {
        // Arrange
        var recipient = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(recipient));
        var notification = NewNotification(recipient.Id, _clock.GetUtcNow().UtcDateTime);
        await SeedAsync(notification);

        // Act
        using var count = await client.GetAsync(Route + "/unread-count");
        using var change = await client.PostAsJsonAsync(Route + "/acknowledge", new { notificationIds = new[] { notification.Id } });

        // Assert
        await HttpAssert.ProblemAsync(count, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(change, HttpStatusCode.NotFound);
        await using var db = Environment.CreateDbContext();
        Assert.Null((await db.Notifications.AsNoTracking().SingleAsync()).SeenAt);
    }

    [Fact]
    public async Task Query_OnTwoRecipients_PagesOnlyCurrentNotificationsAndCountsUnseen()
    {
        // Arrange
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        var recipient = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(recipient));
        var now = _clock.GetUtcNow().UtcDateTime;
        var seen = NewNotification(recipient.Id, now, now);
        var first = NewNotification(recipient.Id, now.AddDays(-1), id: Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var second = NewNotification(recipient.Id, first.CreatedAt, id: Guid.Parse("00000000-0000-0000-0000-000000000002"));
        var foreign = NewNotification(other.Id, now);
        await SeedAsync(seen, second, first, foreign);

        // Act
        using var unseenResponse = await client.GetAsync(Route + "?pageSize=1");
        using var nextResponse = await client.GetAsync(Route + "?filter=unseen&pageSize=1&page=2");
        using var allResponse = await client.GetAsync(Route + "?filter=all");
        var count = await ReadCountAsync(client);
        var adminCount = await ReadCountAsync(admin);
        using var adminResponse = await admin.GetAsync(Route + "?filter=all");

        // Assert
        var unseen = await ReadPageAsync(unseenResponse);
        Assert.True(unseenResponse.Headers.CacheControl?.NoStore);
        Assert.Equal(2, unseen.TotalCount);
        Assert.True(unseen.HasNextPage);
        Assert.Equal(first.Id, Assert.Single(unseen.Items).Id);
        Assert.Equal(second.Id, Assert.Single((await ReadPageAsync(nextResponse)).Items).Id);
        var all = await ReadPageAsync(allResponse);
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(new[] { seen.Id, first.Id, second.Id }, all.Items.Select(item => item.Id));
        Assert.True(all.Items[0].IsSeen);
        Assert.Equal(2, count);
        Assert.Equal(0, adminCount);
        Assert.Empty((await ReadPageAsync(adminResponse)).Items);
    }

    [Fact]
    public async Task MarkAsSeen_OnAvailableBatch_SavesOnlySelectedUnseenRowsAndKeepsFirstTime()
    {
        // Arrange
        var recipient = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(recipient));
        var now = _clock.GetUtcNow().UtcDateTime;
        var first = NewNotification(recipient.Id, now);
        var second = NewNotification(recipient.Id, now);
        var alreadySeen = NewNotification(recipient.Id, now.AddDays(-1), now.AddDays(-1));
        var unselected = NewNotification(recipient.Id, now);
        await SeedAsync(first, second, alreadySeen, unselected);
        Guid[] ids = [first.Id, second.Id, alreadySeen.Id, .. Enumerable.Repeat(first.Id, 97)];

        // Act
        var responses = await Task.WhenAll(MarkAsSeenAsync(client, ids), MarkAsSeenAsync(client, [second.Id]));
        _clock.Advance(TimeSpan.FromMinutes(1));
        using var repeat = await MarkAsSeenAsync(client, ids);
        using var unseenResponse = await client.GetAsync(Route);
        using var allResponse = await client.GetAsync(Route + "?filter=all");

        // Assert
        foreach (var response in responses)
        {
            using (response)
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
        Assert.Equal(HttpStatusCode.NoContent, repeat.StatusCode);
        Assert.Equal(unselected.Id, Assert.Single((await ReadPageAsync(unseenResponse)).Items).Id);
        Assert.Equal(3, (await ReadPageAsync(allResponse)).Items.Count(item => item.IsSeen));
        Assert.Equal(1, await ReadCountAsync(client));
        await using var db = Environment.CreateDbContext();
        var rows = await db.Notifications.AsNoTracking().ToDictionaryAsync(item => item.Id);
        Assert.Equal(now, rows[first.Id].SeenAt);
        Assert.Equal(now, rows[second.Id].SeenAt);
        Assert.Equal(alreadySeen.SeenAt, rows[alreadySeen.Id].SeenAt);
        Assert.Null(rows[unselected.Id].SeenAt);
    }

    [Fact]
    public async Task MarkAsSeen_OnUnavailableOrInvalidSelection_DoesNotChangeAnyRows()
    {
        // Arrange
        var owner = await Environment.CreateActorAsync("Admin");
        var other = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(owner));
        var now = _clock.GetUtcNow().UtcDateTime;
        var owned = NewNotification(owner.Id, now);
        var foreign = NewNotification(other.Id, now);
        var expired = NewNotification(owner.Id, now.AddDays(-30), now.AddDays(-30));
        await SeedAsync(owned, foreign, expired);

        // Act & Assert
        foreach (var unavailable in new[] { foreign.Id, expired.Id, Guid.NewGuid() })
        {
            using var response = await MarkAsSeenAsync(client, [owned.Id, unavailable]);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.NotFound);
            Assert.DoesNotContain(unavailable.ToString(), await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        foreach (var invalid in new[] { Array.Empty<Guid>(), Enumerable.Repeat(owned.Id, 101).ToArray() })
        {
            using var response = await MarkAsSeenAsync(client, invalid);
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        }
        using var filter = await client.GetAsync(Route + "?filter=read");
        await HttpAssert.ProblemAsync(filter, HttpStatusCode.BadRequest);
        using var page = await client.GetAsync(Route + "?pageSize=101");
        await HttpAssert.ProblemAsync(page, HttpStatusCode.BadRequest);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.Notifications.AsNoTracking().CountAsync(item => item.SeenAt == null));
        Assert.Equal(1, await ReadCountAsync(client));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    public async Task Endpoints_OnInsufficientAccess_RejectAllOperations(string? role, HttpStatusCode status)
    {
        // Arrange
        using var client = await Environment.CreateRoleClientAsync(role);

        // Act
        using var list = await client.GetAsync(Route);
        using var count = await client.GetAsync(Route + "/unseen-count");
        using var seen = await MarkAsSeenAsync(client, [Guid.NewGuid()]);

        // Assert
        await HttpAssert.ProblemAsync(list, status);
        await HttpAssert.ProblemAsync(count, status);
        await HttpAssert.ProblemAsync(seen, status);
    }

    [Fact]
    public async Task Create_OnValidText_PersistsSeparateTextAndUnseenStatus()
    {
        // Arrange
        var recipient = await Environment.CreateActorAsync("User");
        await using var scope = Environment.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<INotificationsService>();
        var request = CreateRequest(recipient.Id);

        // Act
        var result = await service.CreateAsync(request);

        // Assert
        Assert.False(result.IsSeen);
        await using var db = Environment.CreateDbContext();
        var row = await db.Notifications.AsNoTracking().SingleAsync(item => item.Id == result.Id);
        Assert.Equal(recipient.Id, row.RecipientId);
        Assert.Equal(request.Title, row.Title);
        Assert.Equal(request.Description, row.Description);
        Assert.Equal(request.Kind, row.Kind);
        Assert.Equal(request.Context.ActorUserId, row.ActorUserId);
        Assert.Null(row.SeenAt);
        request.Title = new string('x', Notification.TitleMaxLength + 1);
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request));
        await Assert.ThrowsAsync<NotFoundException>(() => service.CreateAsync(CreateRequest(Guid.NewGuid().ToString())));
        Assert.Equal(1, await db.Notifications.CountAsync());
    }

    [Theory]
    [InlineData(1, "NewFollower", "actorUserId")]
    [InlineData(2, "InvitationReceived", "actorUserId", "campaignId", "invitationId")]
    [InlineData(3, "InvitationAccepted", "actorUserId", "campaignId", "invitationId")]
    [InlineData(4, "InvitationDeclined", "actorUserId", "campaignId", "invitationId")]
    [InlineData(5, "SessionDateChanged", "actorUserId", "campaignId", "sessionId")]
    [InlineData(6, "SessionCancelled", "actorUserId", "campaignId", "sessionId")]
    [InlineData(7, "CampaignCompleted", "actorUserId", "campaignId")]
    [InlineData(8, "CampaignParticipantLeft", "actorUserId", "campaignId")]
    [InlineData(9, "CampaignParticipantRemoved", "actorUserId", "campaignId", "participantUserId")]
    [InlineData(10, "CampaignMasterChanged", "actorUserId", "campaignId", "previousMasterUserId", "newMasterUserId")]
    public async Task Create_OnKindSpecificContext_RequiresExactFieldsAndReturnsThemOverHttp(
        int value, string kind, params string[] fields)
    {
        // Arrange
        var recipient = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(recipient));
        await using var scope = Environment.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<INotificationsService>();
        var request = CreateRequest(recipient.Id);
        request.Kind = (NotificationKind)value;
        var ids = new Dictionary<string, string>
        {
            ["actorUserId"] = "actor-id",
            ["participantUserId"] = "participant-id",
            ["previousMasterUserId"] = "previous-master-id",
            ["newMasterUserId"] = "new-master-id",
            ["campaignId"] = Guid.NewGuid().ToString(),
            ["invitationId"] = Guid.NewGuid().ToString(),
            ["sessionId"] = Guid.NewGuid().ToString(),
        };
        request.Context = BuildContext();

        // Act
        var created = await service.CreateAsync(request);
        using var response = await client.GetAsync(Route);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = Assert.Single(json.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(created.Id, item.GetProperty("id").GetGuid());
        Assert.Equal(kind, item.GetProperty("kind").GetString());
        var properties = item.GetProperty("context").EnumerateObject().ToArray();
        Assert.Equal(fields.Order(StringComparer.Ordinal), properties.Select(p => p.Name).Order(StringComparer.Ordinal));
        foreach (var property in properties)
            Assert.Equal(ids[property.Name], property.Value.GetString());

        // Act & Assert
        foreach (var field in ids.Keys)
        {
            request.Context = BuildContext(field);
            await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request, new CancellationToken(true)));
        }
        await using var db = Environment.CreateDbContext();
        Assert.Equal(1, await db.Notifications.CountAsync());

        NotificationContext BuildContext(string? changedField = null)
        {
            string? GetId(string name) => fields.Contains(name, StringComparer.Ordinal) != (name == changedField)
                ? ids[name]
                : null;

            Guid? GetGuid(string name) => GetId(name) is { } value ? Guid.Parse(value) : null;

            return new NotificationContext
            {
                ActorUserId = GetId("actorUserId"),
                ParticipantUserId = GetId("participantUserId"),
                PreviousMasterUserId = GetId("previousMasterUserId"),
                NewMasterUserId = GetId("newMasterUserId"),
                CampaignId = GetGuid("campaignId"),
                InvitationId = GetGuid("invitationId"),
                SessionId = GetGuid("sessionId"),
            };
        }
    }

    [Fact]
    public async Task Create_OnMissingKindOrInvalidIds_RejectsBeforeDatabaseAccess()
    {
        // Arrange
        await using var scope = Environment.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<INotificationsService>();
        var request = CreateRequest("recipient-id");
        var cancellation = new CancellationToken(true);

        // Act & Assert
        request.Kind = default;
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request, cancellation));
        request.Kind = (NotificationKind)int.MaxValue;
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request, cancellation));
        request.Kind = NotificationKind.NewFollower;
        request.Context = null!;
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request, cancellation));
        request.Context = new NotificationContext { ActorUserId = " " };
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request, cancellation));
        request.Context = new NotificationContext { ActorUserId = "actor\0id" };
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request, cancellation));
        request.Kind = NotificationKind.CampaignCompleted;
        request.Context = new NotificationContext { ActorUserId = "actor-id", CampaignId = Guid.Empty };
        await Assert.ThrowsAsync<BusinessValidationException>(() => service.CreateAsync(request, cancellation));
    }

    [Fact]
    public async Task Delete_OnConcurrentCreation_RemovesOnlyTargetRowsAndRejectsTheRacingInsert()
    {
        // Arrange
        var recipient = await Environment.CreateActorAsync("User");
        var other = await Environment.CreateActorAsync("User");
        var now = _clock.GetUtcNow().UtcDateTime;
        var foreign = NewNotification(other.Id, now);
        await SeedAsync(NewNotification(recipient.Id, now), NewNotification(recipient.Id, now, now), foreign);
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        await using var scope = Environment.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<INotificationsService>();
        var gate = new AsyncGate();
        _save.BeforeSave = _ => gate.EnterAsync();

        // Act
        var creating = service.CreateAsync(CreateRequest(recipient.Id));
        try
        {
            await gate.Arrived;
            _save.BeforeSave = null;
            using var deletion = await admin.DeleteAsync($"/api/users/{recipient.Id}");
            Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        }
        finally
        {
            gate.Release();
        }

        // Assert
        await Assert.ThrowsAsync<ConflictException>(async () => await creating);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(foreign.Id, (await db.Notifications.AsNoTracking().SingleAsync()).Id);
        await using var freshScope = Environment.Services.CreateAsyncScope();
        var fresh = freshScope.ServiceProvider.GetRequiredService<INotificationsService>();
        await Assert.ThrowsAsync<NotFoundException>(() => fresh.CreateAsync(CreateRequest(recipient.Id)));
    }

    private static CreateNotificationRequest CreateRequest(string recipientId) => new()
    {
        RecipientId = recipientId,
        Title = " Title ",
        Description = "Separate description",
        Kind = NotificationKind.NewFollower,
        Context = new NotificationContext { ActorUserId = "actor-id" },
    };

    private static Notification NewNotification(string recipientId, DateTime createdAt, DateTime? seenAt = null,
        Guid? id = null) => new()
        {
            Id = id ?? Guid.NewGuid(),
            RecipientId = recipientId,
            Title = "Title",
            Description = "Description",
            Kind = NotificationKind.NewFollower,
            ActorUserId = "actor-id",
            CreatedAt = createdAt,
            SeenAt = seenAt,
        };

    private async Task SeedAsync(params Notification[] notifications)
    {
        await using var db = Environment.CreateDbContext();
        db.Notifications.AddRange(notifications);
        await db.SaveChangesAsync();
    }

    private static Task<HttpResponseMessage> MarkAsSeenAsync(HttpClient client, IReadOnlyList<Guid> ids) =>
        client.PostAsJsonAsync(Route + "/seen", new MarkNotificationsAsSeenRequest { NotificationIds = ids });

    private static async Task<int> ReadCountAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Route + "/unseen-count");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return (await response.Content.ReadFromJsonAsync<UnseenNotificationCountResponse>())!.Count;
    }

    private static async Task<PagedResponse<NotificationResponse>> ReadPageAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PagedResponse<NotificationResponse>>())!;
    }

    private sealed class NotificationClock : TimeProvider
    {
        private static readonly DateTimeOffset Epoch = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private long _offset;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Epoch.AddTicks(Interlocked.Read(ref _offset));

        public void Advance(TimeSpan duration) => Interlocked.Add(ref _offset, duration.Ticks);
    }
}
