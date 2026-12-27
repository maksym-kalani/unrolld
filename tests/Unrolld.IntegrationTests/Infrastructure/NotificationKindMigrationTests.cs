using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public sealed class NotificationKindMigrationTests : IntegrationTestBase
{
    private const string PreviousMigration = "20261227140500_AddNotifications";
    private static readonly string[] StoredKinds =
    [
        "NewFollower", "InvitationReceived", "InvitationAccepted", "InvitationDeclined",
        "SessionDateChanged", "SessionCancelled", "GameCompleted", "GameParticipantLeft",
        "GameParticipantRemoved", "GameMasterChanged",
    ];
    private static readonly (string OldName, string NewName)[] RenamedKinds =
    [
        ("GameCompleted", "CampaignCompleted"),
        ("GameParticipantLeft", "CampaignParticipantLeft"),
        ("GameParticipantRemoved", "CampaignParticipantRemoved"),
        ("GameMasterChanged", "CampaignMasterChanged"),
    ];
    private string[] _before = [];
    private string[] _up = [];
    private string[] _down = [];
    private int _upWidth;
    private int _downWidth;

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.EmptyDatabase = true;
        Environment.PrepareDatabase = async db =>
        {
            // Arrange
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration);
            var firstRecipient = await db.Users.Select(user => user.Id).SingleAsync();
            var secondRecipient = Guid.NewGuid().ToString();
            db.Users.Add(new User { Id = secondRecipient, UserName = "migration-recipient" });
            await db.SaveChangesAsync();
            var options = new DbContextOptionsBuilder<PriorNotificationContext>()
                .UseNpgsql(db.Database.GetConnectionString()).Options;
            var now = DateTime.UtcNow;
            await using (var prior = new PriorNotificationContext(options))
            {
                for (var kind = 0; kind < StoredKinds.Length; kind++)
                {
                    for (var state = 0; state < 3; state++)
                    {
                        var notification = new Notification
                        {
                            Id = Guid.NewGuid(),
                            RecipientId = state == 1 ? secondRecipient : firstRecipient,
                            Title = $" Title {kind}-{state} ",
                            Description = $" Description {kind}-{state} ",
                            Kind = (NotificationKind)(kind + 1),
                            ActorUserId = $"actor-{kind}-{state}",
                            ParticipantUserId = $"participant-{kind}-{state}",
                            PreviousMasterUserId = $"previous-{kind}-{state}",
                            NewMasterUserId = $"new-{kind}-{state}",
                            CampaignId = Guid.NewGuid(),
                            InvitationId = Guid.NewGuid(),
                            SessionId = Guid.NewGuid(),
                            CreatedAt = now.AddDays(-60).AddMinutes(kind * 3 + state),
                            SeenAt = state switch { 0 => null, 1 => now.AddDays(-1), _ => now.AddDays(-31) },
                        };
                        prior.Add(notification).Property<string>("StoredKind").CurrentValue = StoredKinds[kind];
                    }
                }
                await prior.SaveChangesAsync();
            }
            _before = await ReadRowsAsync(options);

            // Act
            await migrator.MigrateAsync();
            _up = await ReadRowsAsync(options);
            _upWidth = await ReadWidthAsync(options);
            await migrator.MigrateAsync(PreviousMigration);
            _down = await ReadRowsAsync(options);
            _downWidth = await ReadWidthAsync(options);
            await migrator.MigrateAsync();
        };
    }

    [Fact]
    public void UpgradeAndDowngrade_OnAllKindsAndStates_PreservesEveryNotificationField()
    {
        // Assert
        Assert.Equal(30, _before.Length);
        var expected = _before.Select(row => RenamedKinds.Aggregate(row, (value, kind) =>
            value.Replace($"\"Kind\":\"{kind.OldName}\"", $"\"Kind\":\"{kind.NewName}\"", StringComparison.Ordinal)));
        Assert.Equal(expected, _up);
        Assert.Equal(_before, _down);
        Assert.Equal(26, _upWidth);
        Assert.Equal(22, _downWidth);
    }

    private static async Task<int> ReadWidthAsync(DbContextOptions<PriorNotificationContext> options)
    {
        await using var db = new PriorNotificationContext(options);
        await db.Database.OpenConnectionAsync();
        var columns = await db.Database.GetDbConnection().GetSchemaAsync("Columns", [null, "public", "Notifications", "Kind"]);
        return Convert.ToInt32(columns.Rows[0]["character_maximum_length"], CultureInfo.InvariantCulture);
    }

    private static async Task<string[]> ReadRowsAsync(DbContextOptions<PriorNotificationContext> options)
    {
        await using var db = new PriorNotificationContext(options);
        var rows = await db.Set<Notification>().AsNoTracking().OrderBy(item => item.Id).Select(item => new
        {
            item.Id,
            item.RecipientId,
            item.Title,
            item.Description,
            Kind = EF.Property<string>(item, "StoredKind"),
            item.ActorUserId,
            item.ParticipantUserId,
            item.PreviousMasterUserId,
            item.NewMasterUserId,
            item.CampaignId,
            item.InvitationId,
            item.SessionId,
            item.CreatedAt,
            item.SeenAt,
        }).ToListAsync();
        return rows.Select(row => JsonSerializer.Serialize(row)).ToArray();
    }

    private sealed class PriorNotificationContext(DbContextOptions<PriorNotificationContext> options) : DbContext(options)
    {
        /// <inheritdoc />
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            var notification = modelBuilder.Entity<Notification>();
            notification.ToTable("Notifications");
            notification.Ignore(item => item.Kind);
            notification.Property<string>("StoredKind").HasColumnName("Kind");
        }
    }
}
