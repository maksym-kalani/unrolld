using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.GameSystemReview;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;
using Xunit.Abstractions;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class GameSystemReviewTests(ITestOutputHelper output) : IntegrationTestBase
{
    [Fact]
    public void Model_OnFreshInitialization_KeepsRequiredReviewParentWithoutFilterWarning()
    {
        // Arrange
        using var provider = new ServiceCollection().AddEntityFrameworkNpgsql().BuildServiceProvider();
        List<string> warnings = [];
        using var sut = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(Environment.Settings["ConnectionStrings:DefaultConnection"])
            .UseInternalServiceProvider(provider)
            .LogTo(message =>
            {
                output.WriteLine(message);
                warnings.Add(message);
            }, [CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning])
            .Options);

        // Act
        var model = sut.Model;

        // Assert
        Assert.Empty(warnings);
        var review = model.FindEntityType(typeof(GameSystemReview));
        Assert.NotNull(review);
        var navigation = review.FindNavigation(nameof(GameSystemReview.GameSystem));
        Assert.NotNull(navigation);
        Assert.True(navigation.ForeignKey.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, navigation.ForeignKey.DeleteBehavior);
        var property = Assert.Single(navigation.ForeignKey.Properties);
        Assert.Equal(nameof(GameSystemReview.GameSystemId), property.Name);
        Assert.Equal(typeof(Guid), property.ClrType);
        Assert.False(property.IsNullable);
        Assert.Null(review.FindProperty("DeletedAt"));
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Moderator")]
    [InlineData("Admin")]
    public async Task Create_OnFirstReview_PersistsAndListsAttribution(string role)
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync("Moderator");
        var actor = await Environment.CreateActorAsync(role);
        using var author = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        using var systemResponse = await staff.PostAsJsonAsync("/api/game-systems", new CreateGameSystemRequest { Name = "Review system" });
        Assert.Equal(HttpStatusCode.Created, systemResponse.StatusCode);
        var system = await systemResponse.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        var request = new CreateGameSystemReviewRequest { Rating = 1, Text = " " + new string('x', 1996) + "😀 " };

        // Act
        using var createdResponse = await author.PostAsJsonAsync($"/api/game-systems/{system.Id}/reviews", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<GameSystemReviewResponse>();
        Assert.NotNull(created);
        Assert.Equal($"/api/game-systems/{system.Id}/reviews/{created.Id}", createdResponse.Headers.Location?.OriginalString);
        Assert.Equal(actor.Id, created.AuthorId);
        Assert.Equal(request.Rating, created.Rating);
        Assert.Equal(request.Text, created.Text);
        using var listResponse = await reader.GetAsync($"/api/game-systems/{system.Id}/reviews");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResponse<GameSystemReviewResponse>>();
        Assert.NotNull(list);
        var item = Assert.Single(list.Items);
        Assert.Equal(created.Id, item.Id);
        Assert.Equal(created.AuthorId, item.AuthorId);
        Assert.Equal(created.CreatedAt, item.CreatedAt);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystemReviews.AsNoTracking().SingleAsync();
        Assert.Equal(created.AuthorId, stored.AuthorId);
        Assert.Equal(created.CreatedAt, stored.CreatedAt);
    }

    [Theory]
    [InlineData("Moderator")]
    [InlineData("Admin")]
    public async Task Delete_OnStaffRemoval_EnforcesOwnershipAndAllowsReposting(string staffRole)
    {
        // Arrange
        using var staff = await Environment.CreateAuthenticatedClientAsync(staffRole);
        using var author = await Environment.CreateAuthenticatedClientAsync("User");
        using var other = await Environment.CreateAuthenticatedClientAsync("User");
        using var systemResponse = await staff.PostAsJsonAsync("/api/game-systems",
            new CreateGameSystemRequest { Name = "Review lifecycle" });
        var system = await systemResponse.Content.ReadFromJsonAsync<GameSystemResponse>();
        Assert.NotNull(system);
        using var initialResponse = await author.PostAsJsonAsync($"/api/game-systems/{system.Id}/reviews",
            new CreateGameSystemReviewRequest { Rating = 2, Text = "Initial." });
        Assert.Equal(HttpStatusCode.Created, initialResponse.StatusCode);
        var initial = await initialResponse.Content.ReadFromJsonAsync<GameSystemReviewResponse>();
        Assert.NotNull(initial);

        // Act
        using var duplicate = await author.PostAsJsonAsync($"/api/game-systems/{system.Id}/reviews",
            new CreateGameSystemReviewRequest { Rating = 5, Text = "Replacement post." });
        using var deniedUpdate = await other.PutAsJsonAsync(
            $"/api/game-systems/{system.Id}/reviews/{initial.Id}",
            new UpdateGameSystemReviewRequest { Rating = 5, Text = "Not the author." });
        using var deniedStaffEdit = await staff.PutAsJsonAsync($"/api/game-systems/{system.Id}/reviews/{initial.Id}",
            new UpdateGameSystemReviewRequest { Rating = 1, Text = "Staff edit" });
        using var deniedDelete = await other.DeleteAsync($"/api/game-systems/{system.Id}/reviews/{initial.Id}");
        await using (var before = Environment.CreateDbContext())
        {
            var stored = await before.GameSystemReviews.AsNoTracking().SingleAsync();
            Assert.Equal((initial.Id, initial.Rating, initial.Text), (stored.Id, stored.Rating, stored.Text));
        }
        using var update = await author.PutAsJsonAsync(
            $"/api/game-systems/{system.Id}/reviews/{initial.Id}",
            new UpdateGameSystemReviewRequest { Rating = 5, Text = "Edited." });

        // Assert
        await HttpAssert.ProblemAsync(duplicate, HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(deniedUpdate, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(deniedStaffEdit, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(deniedDelete, HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var edited = await update.Content.ReadFromJsonAsync<GameSystemReviewResponse>();
        Assert.NotNull(edited);
        Assert.Equal(initial.Id, edited.Id);
        Assert.Equal(initial.AuthorId, edited.AuthorId);
        Assert.Equal(initial.CreatedAt, edited.CreatedAt);
        Assert.Equal(5, edited.Rating);
        Assert.Equal("Edited.", edited.Text);
        using var removed = await staff.DeleteAsync($"/api/game-systems/{system.Id}/reviews/{initial.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var repost = await author.PostAsJsonAsync($"/api/game-systems/{system.Id}/reviews",
            new CreateGameSystemReviewRequest { Rating = 3, Text = "Posted again." });
        Assert.Equal(HttpStatusCode.Created, repost.StatusCode);
        var replacement = await repost.Content.ReadFromJsonAsync<GameSystemReviewResponse>();
        Assert.NotNull(replacement);
        Assert.NotEqual(initial.Id, replacement.Id);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.GameSystemReviews.AnyAsync(review => review.Id == initial.Id));
        Assert.Equal(1, await db.GameSystemReviews.CountAsync(review => review.GameSystemId == system.Id));
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("invalid", HttpStatusCode.Unauthorized)]
    [InlineData("", HttpStatusCode.Forbidden)]
    public async Task Reviews_OnUnauthorizedCaller_DeniesEveryAction(string? role, HttpStatusCode expected)
    {
        // Arrange
        var review = await SeedReviewAsync();
        using var client = await Environment.CreateRoleClientAsync(role == "invalid" ? null : role);
        if (role == "invalid")
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");

        // Act & Assert
        await AssertDeniedAsync(client, review, expected);
    }

    [Fact]
    public async Task Query_OnParentDeletion_BlocksAllActionsUntilRestore()
    {
        // Arrange
        var review = await SeedReviewAsync();
        using var staff = await Environment.CreateAuthenticatedClientAsync("Admin");
        string parent = $"/api/game-systems/{review.GameSystemId}";
        await AssertQueryVisibilityAsync(review, true);

        // Act
        using var deletion = await staff.DeleteAsync(parent);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deletion.StatusCode);
        await AssertDeniedAsync(staff, review, HttpStatusCode.NotFound);
        await AssertQueryVisibilityAsync(review, false);
        using var restore = await staff.PostAsync($"{parent}/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        await AssertVisibleAsync(staff, review);
        await AssertQueryVisibilityAsync(review, true);
    }

    [Fact]
    public async Task Query_OnAuthorDeletion_KeepsOriginalAuthorIdWithoutProfileFields()
    {
        // Arrange
        var review = await SeedReviewAsync();
        using var admin = await Environment.CreateAuthenticatedClientAsync("Admin");
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        await AssertVisibleAsync(reader, review);

        // Act
        using var response = await admin.DeleteAsync($"/api/users/{review.AuthorId}");

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await AssertVisibleAsync(reader, review);
        await using var db = Environment.CreateDbContext();
        Assert.NotNull((await db.Users.AsNoTracking().SingleAsync(u => u.Id == review.AuthorId)).DeletedAt);
        Assert.Equal(review.AuthorId, (await db.GameSystemReviews.AsNoTracking().SingleAsync()).AuthorId);
    }

    [Fact]
    public async Task Write_OnMismatchedParent_RejectsAccessToAnotherSystemsReview()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var review = await SeedReviewAsync(actor);
        using var client = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        var other = new GameSystem { Id = Guid.NewGuid(), Name = "Other", CreatedAt = DateTime.UnixEpoch };
        await using (var arrange = Environment.CreateDbContext())
        {
            arrange.GameSystems.Add(other);
            await arrange.SaveChangesAsync();
        }
        string collection = $"/api/game-systems/{other.Id}/reviews";

        // Act
        using var edit = await client.PutAsJsonAsync($"{collection}/{review.Id}", new UpdateGameSystemReviewRequest { Rating = 2, Text = "Wrong" });
        using var remove = await client.DeleteAsync($"{collection}/{review.Id}");
        using var create = await client.PostAsJsonAsync(collection, new CreateGameSystemReviewRequest { Rating = 4, Text = "Separate" });

        // Assert
        await HttpAssert.ProblemAsync(edit, HttpStatusCode.NotFound);
        await HttpAssert.ProblemAsync(remove, HttpStatusCode.NotFound);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        await AssertVisibleAsync(client, review);
        await using var db = Environment.CreateDbContext();
        Assert.Equal(2, await db.GameSystemReviews.AsNoTracking().CountAsync(r => r.AuthorId == actor.Id));
    }

    [Fact]
    public async Task Write_OnInvalidBody_RejectsPostAndPutWithoutChanges()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var review = await SeedReviewAsync(actor);
        using var author = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var other = await Environment.CreateAuthenticatedClientAsync("User");
        string collection = $"/api/game-systems/{review.GameSystemId}/reviews";
        string[] invalid =
        [
            "{\"text\":\"Only text\"}", "{\"rating\":1}",
            "{\"rating\":\"4\",\"text\":\"Quoted\"}", "{\"rating\":1.5,\"text\":\"Fraction\"}",
            JsonSerializer.Serialize(new CreateGameSystemReviewRequest { Rating = 0, Text = "Low" }),
            JsonSerializer.Serialize(new CreateGameSystemReviewRequest { Rating = 6, Text = "High" }),
            JsonSerializer.Serialize(new CreateGameSystemReviewRequest { Rating = 3, Text = " \t" }),
            JsonSerializer.Serialize(new CreateGameSystemReviewRequest { Rating = 3, Text = "a\0b" }),
            JsonSerializer.Serialize(new CreateGameSystemReviewRequest { Rating = 3, Text = new string('x', 1999) + "😀" }),
        ];

        // Act & Assert
        foreach (string json in invalid)
        {
            using var postBody = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using var putBody = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using var post = await other.PostAsync(collection, postBody);
            using var put = await author.PutAsync($"{collection}/{review.Id}", putBody);
            await HttpAssert.ProblemAsync(post, HttpStatusCode.BadRequest);
            await HttpAssert.ProblemAsync(put, HttpStatusCode.BadRequest);
        }
        await using var db = Environment.CreateDbContext();
        Assert.Equal(review.Version, (await db.GameSystemReviews.AsNoTracking().SingleAsync()).Version);
    }

    [Fact]
    public async Task Query_OnSortAndPaging_OrdersOnlyTheSelectedSystemAndBreaksTiesById()
    {
        // Arrange
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var system = new GameSystem { Id = Guid.NewGuid(), Name = "Paged", CreatedAt = DateTime.UnixEpoch };
        string route = $"/api/game-systems/{system.Id}/reviews";
        await SeedReviewAsync();
        await using (var db = Environment.CreateDbContext())
        {
            db.GameSystems.Add(system);
            for (int i = 1; i <= 3; i++)
            {
                var actor = await Environment.CreateActorAsync("User");
                db.GameSystemReviews.Add(new GameSystemReview
                {
                    Id = new Guid(i, 0, 0, new byte[8]),
                    AuthorId = actor.Id,
                    GameSystemId = system.Id,
                    CreatedAt = DateTime.UnixEpoch.AddDays(i == 1 ? 0 : 1),
                    Rating = i == 2 ? 1 : 5,
                    Text = $"R{i}",
                });
            }
            await db.SaveChangesAsync();
        }

        // Act & Assert
        (string Query, string Order)[] cases =
        [
            ("", "R2,R3,R1"),
            ("?sortBy=CreatedAt&sortDirection=Asc", "R1,R2,R3"),
            ("?sortBy=CreatedAt&sortDirection=Desc", "R2,R3,R1"),
            ("?sortBy=Rating&sortDirection=Asc", "R2,R1,R3"),
            ("?sortBy=rating&sortDirection=Desc", "R1,R3,R2"),
        ];
        foreach (var (query, order) in cases)
        {
            var page = await reader.GetFromJsonAsync<PagedResponse<GameSystemReviewResponse>>(route + query);
            Assert.NotNull(page);
            Assert.Equal(3, page.TotalCount);
            Assert.Equal(1, page.Page);
            Assert.Equal(20, page.PageSize);
            Assert.Equal(order.Split(','), page.Items.Select(item => item.Text));
        }
        var second = await reader.GetFromJsonAsync<PagedResponse<GameSystemReviewResponse>>(route + "?pageSize=1&page=2");
        Assert.NotNull(second);
        Assert.Equal("R3", Assert.Single(second.Items).Text);
        var beyond = await reader.GetFromJsonAsync<PagedResponse<GameSystemReviewResponse>>(route + "?pageSize=100&page=2");
        Assert.NotNull(beyond);
        Assert.Empty(beyond.Items);
        Assert.Equal(3, beyond.TotalCount);
        string[] invalid = ["page=0", "pageSize=0", "pageSize=101", "page=2147483647", "sortBy=Text", "sortDirection=9"];
        foreach (string query in invalid)
        {
            using var response = await reader.GetAsync($"{route}?{query}");
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        }
    }

    private async Task<GameSystemReview> SeedReviewAsync(TestActor? actor = null)
    {
        actor ??= await Environment.CreateActorAsync("User");
        await using var db = Environment.CreateDbContext();
        var review = new GameSystemReview
        {
            Id = Guid.NewGuid(),
            GameSystem = new GameSystem { Id = Guid.NewGuid(), Name = "Rules", CreatedAt = DateTime.UnixEpoch },
            AuthorId = actor.Id,
            CreatedAt = DateTime.UnixEpoch,
            Text = "Original",
            Rating = 5,
        };
        db.GameSystemReviews.Add(review);
        await db.SaveChangesAsync();
        return review;
    }

    private async Task AssertDeniedAsync(HttpClient client, GameSystemReview review, HttpStatusCode status)
    {
        string route = $"/api/game-systems/{review.GameSystemId}/reviews";
        using var list = await client.GetAsync(route);
        using var post = await client.PostAsJsonAsync(route, new CreateGameSystemReviewRequest { Rating = 2, Text = "New" });
        using var put = await client.PutAsJsonAsync($"{route}/{review.Id}", new UpdateGameSystemReviewRequest { Rating = 1, Text = "Edit" });
        using var delete = await client.DeleteAsync($"{route}/{review.Id}");
        await HttpAssert.ProblemAsync(list, status);
        await HttpAssert.ProblemAsync(post, status);
        await HttpAssert.ProblemAsync(put, status);
        await HttpAssert.ProblemAsync(delete, status);
        await using var db = Environment.CreateDbContext();
        var stored = await db.GameSystemReviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.Equal((review.Id, review.Version), (stored.Id, stored.Version));
    }

    private async Task AssertQueryVisibilityAsync(GameSystemReview review, bool visible)
    {
        await using var db = Environment.CreateDbContext();
        var direct = await db.GameSystemReviews.AsNoTracking().ToListAsync();
        var included = await db.GameSystemReviews.AsNoTracking().Include(item => item.GameSystem).ToListAsync();
        Guid[] expected = visible ? [review.Id] : [];
        Assert.Equal(included.Select(item => item.Id), direct.Select(item => item.Id));
        Assert.Equal(expected, included.Select(item => item.Id));

        var retained = await db.GameSystemReviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().SingleAsync();
        var retainedWithParent = await db.GameSystemReviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().Include(item => item.GameSystem).SingleAsync();
        foreach (var stored in new[] { retained, retainedWithParent })
        {
            Assert.Equal((review.Id, review.GameSystemId, review.AuthorId, review.Rating, review.Text, review.CreatedAt, review.Version),
                (stored.Id, stored.GameSystemId, stored.AuthorId, stored.Rating, stored.Text, stored.CreatedAt, stored.Version));
        }
        Assert.Equal(review.GameSystemId, retainedWithParent.GameSystem.Id);
        Assert.Equal(visible, retainedWithParent.GameSystem.DeletedAt is null);
    }

    private static async Task AssertVisibleAsync(HttpClient client, GameSystemReview review)
    {
        var page = await client.GetFromJsonAsync<PagedResponse<JsonElement>>($"/api/game-systems/{review.GameSystemId}/reviews");
        Assert.NotNull(page);
        Assert.Equal(1, page.TotalCount);
        var item = Assert.Single(page.Items);
        string[] fields = ["authorId", "createdAt", "id", "rating", "text"];
        Assert.Equal(fields, item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(review.AuthorId, item.GetProperty("authorId").GetString());
        Assert.Equal(review.Id, item.GetProperty("id").GetGuid());
        Assert.Equal(review.CreatedAt, item.GetProperty("createdAt").GetDateTime());
        Assert.Equal(review.Rating, item.GetProperty("rating").GetInt32());
        Assert.Equal(review.Text, item.GetProperty("text").GetString());
    }
}
