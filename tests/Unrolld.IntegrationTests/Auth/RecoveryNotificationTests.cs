using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RecoveryNotificationTests : IntegrationTestBase
{
    private readonly NotificationLogFault _notification = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment() => Environment.ConfigureServices = services =>
        services.AddLogging(logging => logging.AddProvider(_notification));

    [Fact]
    public async Task ForgotPassword_OnNotifierFailure_DoesNotDiscloseExistenceOrEligibility()
    {
        // Arrange
        var eligible = await Environment.CreateActorAsync("User");
        var banned = await Environment.CreateActorAsync("User");
        var deleted = await Environment.CreateActorAsync("User");
        await using (var arrange = Environment.CreateDbContext())
        {
            var user = await arrange.Users.SingleAsync(x => x.Id == deleted.Id);
            user.DeletedAt = DateTime.UtcNow;
            arrange.UserBans.Add(new UserBan
            {
                Id = Guid.NewGuid(),
                UserId = banned.Id,
                BannedAt = DateTime.UtcNow,
                Reason = "restricted notification"
            });
            await arrange.SaveChangesAsync();
        }
        using var client = Environment.CreateClient();
        _notification.Enabled = true;

        // Act & Assert
        foreach (string email in new[] { eligible.Email, banned.Email, deleted.Email, "missing@example.test" })
        {
            using var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = email });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        }
        Assert.Equal(1, _notification.Failures);
        Assert.Contains(Environment.Logs.Entries, x => x.Level == LogLevel.Error
            && x.Exception?.ToString().Contains("injected-notification-failure", StringComparison.Ordinal) == true);
        await using var db = Environment.CreateDbContext();
        Assert.Empty(await db.RefreshTokens.AsNoTracking().ToListAsync());
    }
}
