using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class PasswordRecoveryPolicyTests : IntegrationTestBase
{
    [Theory]
    [InlineData("short")]
    [InlineData("long")]
    [InlineData("uppercase")]
    [InlineData("lowercase")]
    [InlineData("digit")]
    [InlineData("special")]
    public async Task ResetPassword_OnInvalidPolicy_ReturnsSameErrorsRegardlessOfAccountOrProof(string category)
    {
        // Arrange
        var eligible = await Environment.CreateActorAsync("User");
        var banned = await Environment.CreateActorAsync("User");
        var deleted = await Environment.CreateActorAsync("User");
        var used = await Environment.CreateActorAsync("User");
        string usedProof = await RecoveryTests.ResetTokenAsync(Environment, used);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, eligible);
        string bannedProof = await RecoveryTests.ResetTokenAsync(Environment, banned);
        string deletedProof = await RecoveryTests.ResetTokenAsync(Environment, deleted);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == deleted.Id);
            user.DeletedAt = DateTime.UtcNow;
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = banned.Id,
                BannedAt = DateTime.UtcNow,
                Reason = "restricted recovery"
            });
            await arrange.SaveChangesAsync();
        }
        using var client = Environment.CreateClient();
        using var useProof = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = used.Email,
            Token = usedProof,
            NewPassword = AccountAccessTests.Password("minimum")
        });
        Assert.Equal(HttpStatusCode.OK, useProof.StatusCode);
        string[] ids = [eligible.Id, banned.Id, deleted.Id, used.Id];
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        var cases = new[]
        {
            (eligible.Email, proof),
            (eligible.Email, proof + "invalid"),
            ("unknown@example.test", proof),
            (banned.Email, bannedProof),
            (deleted.Email, deletedProof),
            (used.Email, usedProof)
        };
        string? expected = null;

        // Act & Assert
        foreach (var (email, token) in cases)
        {
            using var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = email,
                Token = token,
                NewPassword = AccountAccessTests.Password(category)
            });
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
            using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.True(body.RootElement.TryGetProperty("errors", out var fieldErrors));
            string errors = fieldErrors.GetRawText();
            expected ??= errors;
            Assert.Equal(expected, errors);
        }
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
        foreach (var user in await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync())
        {
            Assert.True(before[user.Id].PasswordHash == user.PasswordHash);
            Assert.True(before[user.Id].SecurityStamp == user.SecurityStamp);
            Assert.Equal(before[user.Id].AccessFailedCount, user.AccessFailedCount);
            Assert.Equal(before[user.Id].LockoutEnd, user.LockoutEnd);
            Assert.Equal(before[user.Id].DeletedAt, user.DeletedAt);
        }
    }

    [Fact]
    public async Task ResetPassword_OnUnknownRestrictedInvalidOrUsedProof_ReturnsSameSafeFailure()
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var banned = await Environment.CreateActorAsync("User");
        var deleted = await Environment.CreateActorAsync("User");
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        string bannedProof = await RecoveryTests.ResetTokenAsync(Environment, banned);
        string deletedProof = await RecoveryTests.ResetTokenAsync(Environment, deleted);
        using var client = Environment.CreateClient();
        using var used = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });
        Assert.Equal(HttpStatusCode.OK, used.StatusCode);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == deleted.Id);
            user.DeletedAt = DateTime.UtcNow;
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = banned.Id,
                BannedAt = DateTime.UtcNow,
                Reason = "restricted completion"
            });
            await arrange.SaveChangesAsync();
        }
        string[] ids = [actor.Id, banned.Id, deleted.Id];
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
        string? expectedTitle = null;
        var cases = new[]
        {
            (actor.Email, proof),
            (actor.Email, proof + "invalid"),
            ("missing@example.test", proof),
            (banned.Email, bannedProof),
            (deleted.Email, deletedProof)
        };

        // Act & Assert
        foreach (var (email, token) in cases)
        {
            using var response = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
            {
                Email = email,
                Token = token,
                NewPassword = AccountAccessTests.Password("maximum")
            });
            await HttpAssert.ProblemAsync(response, HttpStatusCode.BadRequest);
            using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            string title = body.RootElement.GetProperty("title").GetString()!;
            expectedTitle ??= title;
            Assert.Equal(expectedTitle, title);
            Assert.False(body.RootElement.TryGetProperty("errors", out _));
            Assert.False(title.Contains(email, StringComparison.Ordinal));
            Assert.False(title.Contains(token, StringComparison.Ordinal));
        }
        await using var db = Environment.CreateDbContext();
        foreach (var user in await db.Users.AsNoTracking().Where(x => ids.Contains(x.Id)).ToListAsync())
        {
            Assert.True(before[user.Id].PasswordHash == user.PasswordHash);
            Assert.True(before[user.Id].SecurityStamp == user.SecurityStamp);
            Assert.Equal(before[user.Id].DeletedAt, user.DeletedAt);
        }
    }

    [Theory]
    [InlineData("ban")]
    [InlineData("deletion")]
    public async Task Recovery_OnRestrictedAccount_RejectsProofWithoutNotificationOrWrites(string restriction)
    {
        // Arrange
        var actor = await Environment.CreateActorAsync("User");
        var auth = await Environment.LoginAsync(actor);
        string proof = await RecoveryTests.ResetTokenAsync(Environment, actor);
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == actor.Id);
            user.AccessFailedCount = 4;
            user.LockoutEnd = DateTimeOffset.MaxValue;
            if (restriction == "deletion")
                user.DeletedAt = DateTime.UtcNow;
            else
                arrange.UserBans.Add(new UserBan
                {
                    Id = Guid.NewGuid(),
                    UserId = actor.Id,
                    BannedAt = DateTime.UtcNow,
                    Reason = "restricted recovery"
                });
            await arrange.SaveChangesAsync();
        }
        await using var baseline = Environment.CreateDbContext();
        var before = await baseline.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        using var client = Environment.CreateClient();

        // Act
        using var forgot = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = actor.Email });
        using var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = actor.Email,
            Token = proof,
            NewPassword = AccountAccessTests.Password("minimum")
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        Assert.Empty(await forgot.Content.ReadAsByteArrayAsync());
        await HttpAssert.ProblemAsync(reset, HttpStatusCode.BadRequest);
        Assert.DoesNotContain(Environment.Logs.Entries, x => x.Category.EndsWith("ConsoleNotificationService", StringComparison.Ordinal));
        await using var db = Environment.CreateDbContext();
        var after = await db.Users.AsNoTracking().SingleAsync(x => x.Id == actor.Id);
        Assert.True(before.PasswordHash == after.PasswordHash);
        Assert.True(before.SecurityStamp == after.SecurityStamp);
        Assert.Equal(before.DeletedAt, after.DeletedAt);
        Assert.Equal(before.LockoutEnd, after.LockoutEnd);
        Assert.Equal(before.AccessFailedCount, after.AccessFailedCount);
        Assert.Null((await db.RefreshTokens.AsNoTracking().SingleAsync(x => x.Token == AccountAccessTests.Hash(auth.RefreshToken))).RevokedAt);
        Assert.Equal(restriction == "ban" ? 1 : 0, await db.UserBans.CountAsync(x => x.UserId == actor.Id));
    }
}
