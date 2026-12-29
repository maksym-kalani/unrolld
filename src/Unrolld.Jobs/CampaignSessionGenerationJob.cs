using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Unrolld.Business.Interfaces;

namespace Unrolld.Jobs;

internal sealed class CampaignSessionGenerationJob(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<CampaignSessionGenerationJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var timeout = new CancellationTokenSource(AttemptTimeout, timeProvider);
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);
                await using var scope = scopeFactory.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<ICampaignService>();
                await service.GenerateSessionsAsync(attempt.Token);
            }
            catch (Exception exception)
            {
                if (stoppingToken.IsCancellationRequested)
                    return;
                logger.LogError(exception, "Scheduled job {JobName} failed", nameof(CampaignSessionGenerationJob));
            }

            await Task.Delay(Interval, timeProvider, stoppingToken);
        }
    }
}
