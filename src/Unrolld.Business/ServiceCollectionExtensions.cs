using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Unrolld.Business.Configuration;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;

namespace Unrolld.Business;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBusiness(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.Configure<StoredFileSettings>(configuration.GetSection(StoredFileSettings.SectionName));
        services.TryAddSingleton<IFileSystem, FileSystemHelper>();
        services.AddScoped<IStoredFileService, StoredFileService>();
        services.AddScoped<IGameSystemService, GameSystemService>();
        services.AddScoped<IGameSystemReviewService, GameSystemReviewService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IBansService, BansService>();
        services.AddScoped<IUsersService, UsersService>();
        services.AddScoped<INotificationService, ConsoleNotificationService>();
        return services;
    }
}
