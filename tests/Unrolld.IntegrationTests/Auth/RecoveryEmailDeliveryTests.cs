using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Unrolld.Business.Configuration;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Models.Auth;
using Unrolld.Data.Entities;
using Xunit;

namespace Unrolld.IntegrationTests.Auth;

public sealed class RecoveryEmailDeliveryTests : IntegrationTestBase
{
    private readonly ScheduledJobClock _clock = new(DateTimeOffset.UtcNow);
    private readonly TransportProbe _transport = new();
    private readonly QueueWriteProbe _queueWrites = new();

    /// <inheritdoc />
    protected override void ConfigureEnvironment()
    {
        Environment.Settings["Email:Brevo:Enabled"] = "true";
        Environment.PrepareDatabase = async _ =>
        {
            var directory = Path.Combine(Environment.KeyDirectory, "credentials");
            Directory.CreateDirectory(directory);
            var username = Path.Combine(directory, "ignore.brevo-username");
            var password = Path.Combine(directory, "ignore.brevo-password");
            await File.WriteAllTextAsync(username, "test-username\r\n");
            await File.WriteAllTextAsync(password, "test-password \r\n");
            Environment.Settings["UNROLLD_CREDENTIALS_DIRECTORY"] = directory;
            Environment.Settings["Email:Brevo:UsernameFile"] = username;
            Environment.Settings["Email:Brevo:PasswordFile"] = password;
        };
        Environment.Interceptors.Add(_queueWrites);
        Environment.ConfigureServices = services =>
        {
            services.AddSingleton<TimeProvider>(_clock);
            services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromMinutes(20));
            services.AddSingleton<IBrevoEmailService>(_transport);
            foreach (var job in services.Where(service => service.ServiceType == typeof(IHostedService)
                && service.ImplementationType?.Name is "CampaignSessionGenerationJob" or "NotificationCleanupJob" or "YearlyRecapJob").ToArray())
                services.Remove(job);
        };
    }

    [Fact]
    public async Task ForgotPassword_OnEnabledEmail_QueuesOnlyEligibleAccountAndSendsUsableToken()
    {
        var delay = await ReadDelayAsync();
        var eligible = await Environment.CreateActorAsync("User");
        var banned = await Environment.CreateActorAsync("User");
        var deleted = await Environment.CreateActorAsync("User");
        await using var db = Environment.CreateDbContext();
        var deletedAccount = await db.Users.SingleAsync(user => user.Id == deleted.Id);
        deletedAccount.DeletedAt = DateTime.UtcNow;
        db.UserBans.Add(new UserBan { UserId = banned.Id, BannedAt = DateTime.UtcNow, Reason = "test" });
        await db.SaveChangesAsync();
        using var client = Environment.CreateClient();

        foreach (var email in new[] { eligible.Email.ToUpperInvariant(), banned.Email, deleted.Email, "missing@example.test" })
            await RequestRecoveryAsync(client, email);

        var brevo = Environment.Services.GetRequiredService<IOptionsMonitor<BrevoEmailSettings>>().CurrentValue;
        Assert.True(brevo.Username == "test-username" && brevo.Password == "test-password ");
        Assert.Equal(0, _transport.AttemptCount);
        var pending = await db.PendingEmails.AsNoTracking().SingleAsync();
        Assert.Equal(eligible.Id, pending.RecipientId);
        Assert.Null(pending.LastAttemptAt);
        delay.Fire();
        var attempt = await _transport.ReadAttemptAsync();
        await ReadDelayAsync();
        Assert.Equal(eligible.Email, attempt.Recipient);
        Assert.False(pending.ProtectedToken.Contains(attempt.Token, StringComparison.Ordinal));
        Assert.False(await db.PendingEmails.AnyAsync());
        Assert.DoesNotContain(Environment.Logs.Entries, entry => entry.Message.Contains(attempt.Token, StringComparison.Ordinal));
        using var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest
        {
            Email = eligible.Email,
            Token = attempt.Token,
            NewPassword = "AnotherPassword1!",
        });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_OnRepeatedRequests_KeepsOriginalEmailUntilSent()
    {
        var delay = await ReadDelayAsync();
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();
        await Task.WhenAll(RequestRecoveryAsync(client, actor.Email), RequestRecoveryAsync(client, actor.Email));
        await using var db = Environment.CreateDbContext();
        var original = await db.PendingEmails.AsNoTracking().SingleAsync();

        await RequestRecoveryAsync(client, actor.Email.ToUpperInvariant());
        var pending = await db.PendingEmails.AsNoTracking().SingleAsync();
        Assert.Equal(original.Id, pending.Id);
        Assert.True(original.ProtectedToken == pending.ProtectedToken);

        delay.Fire();
        await _transport.ReadAttemptAsync();
        await ReadDelayAsync();
        Assert.Equal(1, _transport.AttemptCount);
        Assert.False(await db.PendingEmails.AnyAsync());

        await RequestRecoveryAsync(client, actor.Email);

        var next = await db.PendingEmails.AsNoTracking().SingleAsync();
        Assert.Equal(actor.Id, next.RecipientId);
        Assert.NotEqual(original.Id, next.Id);
        var other = await Environment.CreateActorAsync("User");
        await RequestRecoveryAsync(client, other.Email);
        Assert.True(await db.PendingEmails.AnyAsync(email => email.RecipientId == other.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ForgotPassword_AfterQueuedCodeExpires_SendsOnlyFreshEmail(bool runCleanupFirst)
    {
        var delay = await ReadDelayAsync();
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();
        await RequestRecoveryAsync(client, actor.Email);
        await using var db = Environment.CreateDbContext();
        var expired = await db.PendingEmails.AsNoTracking().SingleAsync();
        var lifespan = Environment.Services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>()
            .Value.TokenLifespan;
        _clock.Advance(lifespan);

        if (runCleanupFirst)
        {
            delay.Fire();
            delay = await ReadDelayAsync();
            Assert.False(await db.PendingEmails.AnyAsync());
            Assert.Equal(0, _transport.AttemptCount);
        }

        await RequestRecoveryAsync(client, actor.Email);
        var fresh = await db.PendingEmails.AsNoTracking().SingleAsync();
        Assert.NotEqual(expired.Id, fresh.Id);
        Assert.Equal(actor.Id, fresh.RecipientId);

        delay.Fire();
        var attempt = await _transport.ReadAttemptAsync();
        await ReadDelayAsync();
        Assert.Equal(actor.Email, attempt.Recipient);
        Assert.Equal(1, _transport.AttemptCount);
        Assert.False(await db.PendingEmails.AnyAsync());
    }

    [Fact]
    public async Task Delivery_OnFailedAndCancelledSends_RetainsRowUntilLaterSuccess()
    {
        var delay = await ReadDelayAsync();
        var actor = await Environment.CreateActorAsync("User");
        using var client = Environment.CreateClient();
        await RequestRecoveryAsync(client, actor.Email);
        _transport.SendOutcome = async (attempt, ct) =>
        {
            if (attempt == 1)
                throw new InvalidOperationException("SMTP rejected the test email");
            if (attempt == 2)
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        };
        await using var db = Environment.CreateDbContext();

        delay.Fire();
        var failed = await _transport.ReadAttemptAsync();
        delay = await ReadDelayAsync();
        var retried = await db.PendingEmails.AsNoTracking().SingleAsync();
        Assert.NotNull(retried.LastAttemptAt);

        delay.Fire();
        var attemptTimeout = await _clock.NextTimerAsync();
        var cancelled = await _transport.ReadAttemptAsync();
        Assert.Equal(TimeSpan.FromSeconds(30), attemptTimeout.DueTime);
        attemptTimeout.Fire();
        delay = await _clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(15), delay.DueTime);
        Assert.Equal(retried.Id, await db.PendingEmails.Select(email => email.Id).SingleAsync());

        delay.Fire();
        var accepted = await _transport.ReadAttemptAsync();
        await ReadDelayAsync();
        Assert.True(accepted.Token == cancelled.Token && accepted.Token == failed.Token);
        Assert.False(await db.PendingEmails.AnyAsync());
        Assert.Contains(Environment.Logs.Entries, entry => entry.Exception?.Message == "SMTP rejected the test email"
            && entry.Message.StartsWith("Recovery email ", StringComparison.Ordinal));
        Assert.DoesNotContain(Environment.Logs.Entries, entry => entry.Message.Contains(accepted.Token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ForgotPassword_OnQueueWriteFailure_ReturnsUniformSuccessWithoutAttempt()
    {
        await ReadDelayAsync();
        var actor = await Environment.CreateActorAsync("User");
        _queueWrites.Fail = true;
        using var client = Environment.CreateClient();

        await RequestRecoveryAsync(client, actor.Email);
        await RequestRecoveryAsync(client, "missing@example.test");

        Assert.Equal(0, _transport.AttemptCount);
        await using var db = Environment.CreateDbContext();
        Assert.False(await db.PendingEmails.AnyAsync());
        Assert.Contains(Environment.Logs.Entries, entry => entry.Message == "Could not queue recovery email"
            && entry.Exception is not null);
    }

    private async Task<ScheduledJobClock.ScheduledTimer> ReadDelayAsync()
    {
        var timeout = await _clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(30), timeout.DueTime);
        var delay = await _clock.NextTimerAsync();
        Assert.Equal(TimeSpan.FromSeconds(15), delay.DueTime);
        Assert.True(timeout.IsDisposed);
        return delay;
    }

    private static async Task RequestRecoveryAsync(HttpClient client, string email)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest { Email = email });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    private sealed class TransportProbe : IBrevoEmailService
    {
        private readonly Channel<(string Recipient, string Token)> _attempts = Channel.CreateUnbounded<(string, string)>();
        private int _attemptCount;

        public int AttemptCount => Volatile.Read(ref _attemptCount);
        public Func<int, CancellationToken, Task>? SendOutcome { get; set; }

        /// <inheritdoc />
        public Task SendAsync(string recipient, string token, CancellationToken ct)
        {
            var attempt = Interlocked.Increment(ref _attemptCount);
            _attempts.Writer.TryWrite((recipient, token));
            return SendOutcome?.Invoke(attempt, ct) ?? Task.CompletedTask;
        }

        public async Task<(string Recipient, string Token)> ReadAttemptAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return await _attempts.Reader.ReadAsync(timeout.Token);
        }
    }

    private sealed class QueueWriteProbe : DbCommandInterceptor
    {
        public bool Fail { get; set; }

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Fail && command.CommandText.StartsWith("INSERT INTO \"PendingEmails\"", StringComparison.Ordinal))
                throw new TimeoutException("Simulated queue insert failure.");

            return ValueTask.FromResult(result);
        }
    }
}
