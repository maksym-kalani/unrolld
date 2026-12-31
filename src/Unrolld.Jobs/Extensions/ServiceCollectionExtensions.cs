using Microsoft.Extensions.DependencyInjection;

namespace Unrolld.Jobs.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddJobs(this IServiceCollection services)
    {
        services.AddHostedService<NotificationCleanupJob>();
        services.AddHostedService<CampaignSessionGenerationJob>();
        services.AddHostedService<YearlyRecapJob>();
        services.AddHostedService<RecoveryEmailJob>();
        return services;
    }
}
