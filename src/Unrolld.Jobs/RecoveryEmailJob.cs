using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Unrolld.Business.Configuration;
using Unrolld.Business.Interfaces;

namespace Unrolld.Jobs;

internal sealed class RecoveryEmailJob(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<BrevoEmailSettings> settings,
    TimeProvider timeProvider,
    ILogger<RecoveryEmailJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.CurrentValue.Enabled)
            return;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var timeout = new CancellationTokenSource(AttemptTimeout, timeProvider);
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);
                await using var scope = scopeFactory.CreateAsyncScope();
                var delivery = scope.ServiceProvider.GetRequiredService<IQueuedEmailService>();
                await delivery.DeliverAsync(attempt.Token);
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested)
                    return;
                logger.LogError(ex, "Recovery email job failed");
            }

            await Task.Delay(Interval, timeProvider, stoppingToken);
        }
    }
}
