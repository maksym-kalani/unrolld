using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Unrolld.Business.Configuration;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;

namespace Unrolld.Business.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBusiness(
        this IServiceCollection services, IConfiguration configuration, string? timeZoneId)
    {
        services.AddSingleton(InstanceCalendarHelper.ResolveInstanceTimeZone(timeZoneId));
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.Configure<StoredFileSettings>(configuration.GetSection(StoredFileSettings.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IFileSystem, FileSystemHelper>();
        services.AddScoped<IStoredFileService, StoredFileService>();
        services.AddScoped<IGameService, GameService>();
        services.AddScoped<ICampaignService, CampaignService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IBansService, BansService>();
        services.AddScoped<IUsersService, UsersService>();
        services.AddScoped<INotificationsService, NotificationsService>();
        services.AddScoped<IFeedService, FeedService>();
        services.AddScoped<IPasswordResetTokenSender, ConsolePasswordResetTokenSender>();
        return services;
    }
}
