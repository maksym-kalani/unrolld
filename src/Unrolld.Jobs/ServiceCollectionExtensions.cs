using Microsoft.Extensions.DependencyInjection;

namespace Unrolld.Jobs;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddJobs(this IServiceCollection services)
    {
        services.AddHostedService<NotificationCleanupJob>();
        return services;
    }
}
