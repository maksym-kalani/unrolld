using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.Review;
using Unrolld.Data;
using Unrolld.Data.Configurations;
using Unrolld.Data.Entities;
using Xunit;
using Xunit.Abstractions;

namespace Unrolld.IntegrationTests.GameSystems;

public sealed class ReviewTests(ITestOutputHelper output) : IntegrationTestBase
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
        var review = model.FindEntityType(typeof(Review));
        Assert.NotNull(review);
        var navigation = review.FindNavigation(nameof(Review.GameSystem));
        Assert.NotNull(navigation);
        Assert.True(navigation.ForeignKey.IsRequired);
        Assert.Equal(DeleteBehavior.Restrict, navigation.ForeignKey.DeleteBehavior);
        var property = Assert.Single(navigation.ForeignKey.Properties);
        Assert.Equal(nameof(Review.GameSystemId), property.Name);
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
        var request = new CreateReviewRequest { GameSystemId = system.Id, Rating = 1, Text = " " + new string('x', 1996) + "😀 " };

        // Act
        using var createdResponse = await author.PostAsJsonAsync("/api/reviews", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<ReviewResponse>();
        Assert.NotNull(created);
        Assert.Equal($"/api/reviews/{created.Id}", createdResponse.Headers.Location?.OriginalString);
        Assert.Equal(actor.Id, created.AuthorId);
        Assert.Equal(request.Rating, created.Rating);
        Assert.Equal(request.Text, created.Text);
        using var listResponse = await reader.GetAsync("/api/reviews");
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var list = await listResponse.Content.ReadFromJsonAsync<PagedResponse<ReviewResponse>>();
        Assert.NotNull(list);
        var item = Assert.Single(list.Items);
        Assert.Equal(created.Id, item.Id);
        Assert.Equal(created.AuthorId, item.AuthorId);
        Assert.Equal(created.CreatedAt, item.CreatedAt);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Reviews.AsNoTracking().SingleAsync();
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
        using var initialResponse = await author.PostAsJsonAsync("/api/reviews",
            new CreateReviewRequest { GameSystemId = system.Id, Rating = 2, Text = "Initial." });
        Assert.Equal(HttpStatusCode.Created, initialResponse.StatusCode);
        var initial = await initialResponse.Content.ReadFromJsonAsync<ReviewResponse>();
        Assert.NotNull(initial);

        // Act
        using var duplicate = await author.PostAsJsonAsync("/api/reviews",
            new CreateReviewRequest { GameSystemId = system.Id, Rating = 5, Text = "Replacement post." });
        using var deniedUpdate = await other.PutAsJsonAsync(
            $"/api/reviews/{initial.Id}",
            new UpdateReviewRequest { Rating = 5, Text = "Not the author." });
        using var deniedStaffEdit = await staff.PutAsJsonAsync($"/api/reviews/{initial.Id}",
            new UpdateReviewRequest { Rating = 1, Text = "Staff edit" });
        using var deniedDelete = await other.DeleteAsync($"/api/reviews/{initial.Id}");
        await using (var before = Environment.CreateDbContext())
        {
            var stored = await before.Reviews.AsNoTracking().SingleAsync();
            Assert.Equal((initial.Id, initial.Rating, initial.Text), (stored.Id, stored.Rating, stored.Text));
        }
        using var update = await author.PutAsJsonAsync(
            $"/api/reviews/{initial.Id}",
            new UpdateReviewRequest { Rating = 5, Text = "Edited." });

        // Assert
        await HttpAssert.ProblemAsync(duplicate, HttpStatusCode.Conflict);
        await HttpAssert.ProblemAsync(deniedUpdate, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(deniedStaffEdit, HttpStatusCode.Forbidden);
        await HttpAssert.ProblemAsync(deniedDelete, HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var edited = await update.Content.ReadFromJsonAsync<ReviewResponse>();
        Assert.NotNull(edited);
        Assert.Equal(initial.Id, edited.Id);
        Assert.Equal(initial.AuthorId, edited.AuthorId);
        Assert.Equal(initial.CreatedAt, edited.CreatedAt);
        Assert.Equal(5, edited.Rating);
        Assert.Equal("Edited.", edited.Text);
        using var removed = await staff.DeleteAsync($"/api/reviews/{initial.Id}");
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var repost = await author.PostAsJsonAsync("/api/reviews",
            new CreateReviewRequest { GameSystemId = system.Id, Rating = 3, Text = "Posted again." });
        Assert.Equal(HttpStatusCode.Created, repost.StatusCode);
        var replacement = await repost.Content.ReadFromJsonAsync<ReviewResponse>();
        Assert.NotNull(replacement);
        Assert.NotEqual(initial.Id, replacement.Id);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.Reviews.AnyAsync(review => review.Id == initial.Id));
        Assert.Equal(1, await db.Reviews.CountAsync(review => review.GameSystemId == system.Id));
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
        var hidden = await staff.GetFromJsonAsync<PagedResponse<ReviewResponse>>("/api/reviews");
        Assert.NotNull(hidden);
        Assert.DoesNotContain(hidden.Items, item => item.Id == review.Id);
        Assert.Equal(0, hidden.TotalCount);
        var hiddenFiltered = await staff.GetFromJsonAsync<PagedResponse<ReviewResponse>>(
            $"/api/reviews?gameSystemId={review.GameSystemId}&authorId={review.AuthorId}");
        Assert.NotNull(hiddenFiltered);
        Assert.Empty(hiddenFiltered.Items);
        Assert.Equal(0, hiddenFiltered.TotalCount);
        using var restore = await staff.PostAsync($"{parent}/restore", null);
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
        await AssertVisibleAsync(staff, review);
        await AssertQueryVisibilityAsync(review, true);
        var restored = await staff.GetFromJsonAsync<PagedResponse<ReviewResponse>>("/api/reviews");
        Assert.NotNull(restored);
        Assert.Equal(review.Id, Assert.Single(restored.Items).Id);
    }

    [Fact]
    public async Task QueryAll_OnFiltersAndPaging_ReturnsVisibleMatchingReviews()
    {
        // Arrange
        var firstAuthor = await Environment.CreateActorAsync("User");
        var secondAuthor = await Environment.CreateActorAsync("User");
        var firstSystem = new GameSystem { Id = Guid.NewGuid(), Name = "First filter system", CreatedAt = DateTime.UnixEpoch };
        var secondSystem = new GameSystem { Id = Guid.NewGuid(), Name = "Second filter system", CreatedAt = DateTime.UnixEpoch };
        Review[] reviews =
        [
            new() { Id = Guid.NewGuid(), GameSystemId = firstSystem.Id, AuthorId = firstAuthor.Id, CreatedAt = DateTime.UnixEpoch.AddDays(1), Rating = 2, Text = "First author one" },
            new() { Id = Guid.NewGuid(), GameSystemId = secondSystem.Id, AuthorId = firstAuthor.Id, CreatedAt = DateTime.UnixEpoch.AddDays(3), Rating = 5, Text = "First author two" },
            new() { Id = Guid.NewGuid(), GameSystemId = firstSystem.Id, AuthorId = secondAuthor.Id, CreatedAt = DateTime.UnixEpoch.AddDays(2), Rating = 4, Text = "Second author" },
        ];
        await using (var db = Environment.CreateDbContext())
        {
            db.GameSystems.AddRange(firstSystem, secondSystem);
            db.Reviews.AddRange(reviews);
            await db.SaveChangesAsync();
        }
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        string route = "/api/reviews";

        // Act & Assert
        var all = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(route);
        Assert.NotNull(all);
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(["First author two", "Second author", "First author one"], all.Items.Select(item => item.Text));
        var byAuthor = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(
            $"{route}?authorId={Uri.EscapeDataString(firstAuthor.Id)}");
        Assert.NotNull(byAuthor);
        Assert.Equal(2, byAuthor.TotalCount);
        Assert.All(byAuthor.Items, item => Assert.Equal(firstAuthor.Id, item.AuthorId));
        var bySystem = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(
            $"{route}?gameSystemId={firstSystem.Id}");
        Assert.NotNull(bySystem);
        Assert.Equal(2, bySystem.TotalCount);
        Assert.All(bySystem.Items, item => Assert.Equal(firstSystem.Id, reviews.Single(review => review.Id == item.Id).GameSystemId));
        var combined = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(
            $"{route}?authorId={Uri.EscapeDataString(firstAuthor.Id)}&gameSystemId={firstSystem.Id}");
        Assert.NotNull(combined);
        Assert.Equal(reviews[0].Id, Assert.Single(combined.Items).Id);
        Assert.Equal(1, combined.TotalCount);
        var missing = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(
            $"{route}?authorId={Guid.NewGuid()}");
        Assert.NotNull(missing);
        Assert.Empty(missing.Items);
        Assert.Equal(0, missing.TotalCount);
        var sorted = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(
            $"{route}?sortBy=Rating&sortDirection=Asc&pageSize=1&page=2");
        Assert.NotNull(sorted);
        Assert.Equal(3, sorted.TotalCount);
        Assert.Equal("Second author", Assert.Single(sorted.Items).Text);
        foreach (string query in new[] { "gameSystemId=not-a-guid", "authorId=a%00b", "page=0", "pageSize=101", "sortBy=Text", "sortDirection=9" })
        {
            using var invalid = await reader.GetAsync($"{route}?{query}");
            await HttpAssert.ProblemAsync(invalid, HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task QueryAll_OnUnauthorizedCaller_DeniesAccess()
    {
        // Arrange
        using var anonymous = await Environment.CreateRoleClientAsync(null);
        using var unrecognized = await Environment.CreateRoleClientAsync("");

        // Act & Assert
        using var anonymousResponse = await anonymous.GetAsync("/api/reviews");
        using var unrecognizedResponse = await unrecognized.GetAsync("/api/reviews");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        await HttpAssert.ProblemAsync(unrecognizedResponse, HttpStatusCode.Forbidden);
        foreach (string role in new[] { "Moderator", "Admin" })
        {
            using var staff = await Environment.CreateAuthenticatedClientAsync(role);
            using var response = await staff.GetAsync("/api/reviews");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Reviews_OnNestedRoutes_AreNoLongerAvailable()
    {
        // Arrange
        var review = await SeedReviewAsync();
        using var author = Environment.CreateBearerClient(await Environment.LoginAsync(
            await Environment.CreateActorAsync("User")));
        string oldRoute = $"/api/game-systems/{review.GameSystemId}/reviews";

        // Act
        using var get = await author.GetAsync(oldRoute);
        using var post = await author.PostAsJsonAsync(oldRoute,
            new CreateReviewRequest { GameSystemId = review.GameSystemId, Rating = 2, Text = "Old route" });
        using var put = await author.PutAsJsonAsync($"{oldRoute}/{review.Id}",
            new UpdateReviewRequest { Rating = 2, Text = "Old route" });
        using var delete = await author.DeleteAsync($"{oldRoute}/{review.Id}");

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Reviews.AsNoTracking().SingleAsync();
        Assert.Equal((review.Id, review.Rating, review.Text), (stored.Id, stored.Rating, stored.Text));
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
        var general = await reader.GetFromJsonAsync<PagedResponse<JsonElement>>($"/api/reviews?authorId={review.AuthorId}");
        Assert.NotNull(general);
        Assert.Equal(1, general.TotalCount);
        var generalItem = Assert.Single(general.Items);
        Assert.Equal(review.AuthorId, generalItem.GetProperty("authorId").GetString());
        Assert.Equal(["authorId", "createdAt", "id", "rating", "text"],
            generalItem.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        await using var db = Environment.CreateDbContext();
        Assert.NotNull((await db.Users.AsNoTracking().SingleAsync(u => u.Id == review.AuthorId)).DeletedAt);
        Assert.Equal(review.AuthorId, (await db.Reviews.AsNoTracking().SingleAsync()).AuthorId);
    }

    [Fact]
    public async Task Write_OnFlatRoutes_UsesStoredParentAndReviewId()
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
        string collection = "/api/reviews";

        // Act
        using var edit = await client.PutAsJsonAsync($"{collection}/{review.Id}", new UpdateReviewRequest { Rating = 2, Text = "Edited by ID" });
        using var create = await client.PostAsJsonAsync(collection, new CreateReviewRequest { GameSystemId = other.Id, Rating = 4, Text = "Separate" });

        // Assert
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var updated = await edit.Content.ReadFromJsonAsync<ReviewResponse>();
        Assert.NotNull(updated);
        Assert.Equal(review.Id, updated.Id);
        Assert.Equal(2, updated.Rating);
        Assert.Equal("Edited by ID", updated.Text);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        await using (var afterEdit = Environment.CreateDbContext())
        {
            var stored = await afterEdit.Reviews.AsNoTracking().SingleAsync(item => item.Id == review.Id);
            Assert.Equal((review.GameSystemId, review.AuthorId), (stored.GameSystemId, stored.AuthorId));
        }
        using var remove = await client.DeleteAsync($"{collection}/{review.Id}");
        Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
        await using var db = Environment.CreateDbContext();
        Assert.Single(await db.Reviews.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Write_OnInvalidBody_RejectsPostAndPutWithoutChanges()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var review = await SeedReviewAsync(actor);
        using var author = Environment.CreateBearerClient(await Environment.LoginAsync(actor));
        using var other = await Environment.CreateAuthenticatedClientAsync("User");
        string collection = "/api/reviews";
        string[] invalid =
        [
            "{\"text\":\"Only text\"}", "{\"rating\":1}",
            "{\"rating\":\"4\",\"text\":\"Quoted\"}", "{\"rating\":1.5,\"text\":\"Fraction\"}",
            JsonSerializer.Serialize(new CreateReviewRequest { GameSystemId = review.GameSystemId, Rating = 0, Text = "Low" }),
            JsonSerializer.Serialize(new CreateReviewRequest { GameSystemId = review.GameSystemId, Rating = 6, Text = "High" }),
            JsonSerializer.Serialize(new CreateReviewRequest { GameSystemId = review.GameSystemId, Rating = 3, Text = " \t" }),
            JsonSerializer.Serialize(new CreateReviewRequest { GameSystemId = review.GameSystemId, Rating = 3, Text = "a\0b" }),
            JsonSerializer.Serialize(new CreateReviewRequest { GameSystemId = review.GameSystemId, Rating = 3, Text = new string('x', 1999) + "😀" }),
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
        foreach (string json in new[]
        {
            "{\"rating\":4,\"text\":\"Missing system\"}",
            "{\"gameSystemId\":null,\"rating\":4,\"text\":\"Null system\"}",
            "{\"gameSystemId\":\"not-a-guid\",\"rating\":4,\"text\":\"Invalid system\"}",
        })
        {
            using var body = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using var post = await other.PostAsync(collection, body);
            await HttpAssert.ProblemAsync(post, HttpStatusCode.BadRequest);
        }
        await using var db = Environment.CreateDbContext();
        Assert.Equal(review.Version, (await db.Reviews.AsNoTracking().SingleAsync()).Version);
    }

    [Fact]
    public async Task Query_OnSortAndPaging_OrdersOnlyTheSelectedSystemAndBreaksTiesById()
    {
        // Arrange
        using var reader = await Environment.CreateAuthenticatedClientAsync("User");
        var system = new GameSystem { Id = Guid.NewGuid(), Name = "Paged", CreatedAt = DateTime.UnixEpoch };
        string route = $"/api/reviews?gameSystemId={system.Id}";
        await SeedReviewAsync();
        await using (var db = Environment.CreateDbContext())
        {
            db.GameSystems.Add(system);
            for (int i = 1; i <= 3; i++)
            {
                var actor = await Environment.CreateActorAsync("User");
                db.Reviews.Add(new Review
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
            ("&sortBy=CreatedAt&sortDirection=Asc", "R1,R2,R3"),
            ("&sortBy=CreatedAt&sortDirection=Desc", "R2,R3,R1"),
            ("&sortBy=Rating&sortDirection=Asc", "R2,R1,R3"),
            ("&sortBy=rating&sortDirection=Desc", "R1,R3,R2"),
        ];
        foreach (var (query, order) in cases)
        {
            var page = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(route + query);
            Assert.NotNull(page);
            Assert.Equal(3, page.TotalCount);
            Assert.Equal(1, page.Page);
            Assert.Equal(20, page.PageSize);
            Assert.Equal(order.Split(','), page.Items.Select(item => item.Text));
        }
        var second = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(route + "&pageSize=1&page=2");
        Assert.NotNull(second);
        Assert.Equal("R3", Assert.Single(second.Items).Text);
        var beyond = await reader.GetFromJsonAsync<PagedResponse<ReviewResponse>>(route + "&pageSize=100&page=2");
        Assert.NotNull(beyond);
        Assert.Empty(beyond.Items);
        Assert.Equal(3, beyond.TotalCount);
        string[] invalid = ["page=0", "pageSize=0", "pageSize=101", "page=2147483647", "sortBy=Text", "sortDirection=9"];
        foreach (string query in invalid)
        {
            using var response = await reader.GetAsync($"{route}&{query}");
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
        }
    }

    private async Task<Review> SeedReviewAsync(TestActor? actor = null)
    {
        actor ??= await Environment.CreateActorAsync("User");
        await using var db = Environment.CreateDbContext();
        var review = new Review
        {
            Id = Guid.NewGuid(),
            GameSystem = new GameSystem { Id = Guid.NewGuid(), Name = "Rules", CreatedAt = DateTime.UnixEpoch },
            AuthorId = actor.Id,
            CreatedAt = DateTime.UnixEpoch,
            Text = "Original",
            Rating = 5,
        };
        db.Reviews.Add(review);
        await db.SaveChangesAsync();
        return review;
    }

    private async Task AssertDeniedAsync(HttpClient client, Review review, HttpStatusCode status)
    {
        string route = "/api/reviews";
        using var list = await client.GetAsync(route);
        using var post = await client.PostAsJsonAsync(route, new CreateReviewRequest { GameSystemId = review.GameSystemId, Rating = 2, Text = "New" });
        using var put = await client.PutAsJsonAsync($"{route}/{review.Id}", new UpdateReviewRequest { Rating = 1, Text = "Edit" });
        using var delete = await client.DeleteAsync($"{route}/{review.Id}");
        if (status == HttpStatusCode.NotFound)
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            var page = await list.Content.ReadFromJsonAsync<PagedResponse<ReviewResponse>>();
            Assert.NotNull(page);
            Assert.Empty(page.Items);
            Assert.Equal(0, page.TotalCount);
        }
        else
            await HttpAssert.ProblemAsync(list, status);
        await HttpAssert.ProblemAsync(post, status);
        await HttpAssert.ProblemAsync(put, status);
        await HttpAssert.ProblemAsync(delete, status);
        await using var db = Environment.CreateDbContext();
        var stored = await db.Reviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName]).AsNoTracking().SingleAsync();
        Assert.Equal((review.Id, review.Version), (stored.Id, stored.Version));
    }

    private async Task AssertQueryVisibilityAsync(Review review, bool visible)
    {
        await using var db = Environment.CreateDbContext();
        var direct = await db.Reviews.AsNoTracking().ToListAsync();
        var included = await db.Reviews.AsNoTracking().Include(item => item.GameSystem).ToListAsync();
        Guid[] expected = visible ? [review.Id] : [];
        Assert.Equal(included.Select(item => item.Id), direct.Select(item => item.Id));
        Assert.Equal(expected, included.Select(item => item.Id));

        var retained = await db.Reviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().SingleAsync();
        var retainedWithParent = await db.Reviews.IgnoreQueryFilters([SoftDeleteConfiguration.FilterName])
            .AsNoTracking().Include(item => item.GameSystem).SingleAsync();
        foreach (var stored in new[] { retained, retainedWithParent })
        {
            Assert.Equal((review.Id, review.GameSystemId, review.AuthorId, review.Rating, review.Text, review.CreatedAt, review.Version),
                (stored.Id, stored.GameSystemId, stored.AuthorId, stored.Rating, stored.Text, stored.CreatedAt, stored.Version));
        }
        Assert.Equal(review.GameSystemId, retainedWithParent.GameSystem.Id);
        Assert.Equal(visible, retainedWithParent.GameSystem.DeletedAt is null);
    }

    private static async Task AssertVisibleAsync(HttpClient client, Review review)
    {
        var page = await client.GetFromJsonAsync<PagedResponse<JsonElement>>(
            $"/api/reviews?gameSystemId={review.GameSystemId}&authorId={Uri.EscapeDataString(review.AuthorId)}");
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
