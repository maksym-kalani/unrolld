using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Unrolld.Business.Configuration;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;

namespace Unrolld.Business;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBusiness(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.AddScoped<IGameSystemService, GameSystemService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IBansService, BansService>();
        services.AddScoped<IUsersService, UsersService>();
        services.AddScoped<IAccountWriteCoordinator, AccountWriteCoordinator>();
        services.AddScoped<INotificationService, ConsoleNotificationService>();
        return services;
    }
}
