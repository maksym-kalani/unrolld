using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;
using NodaTime.TimeZones;
using Unrolld.Business.Configuration;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;

namespace Unrolld.Business;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBusiness(
        this IServiceCollection services, IConfiguration configuration, string? timeZoneId)
    {
        services.AddSingleton(ResolveInstanceTimeZone(timeZoneId));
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
        services.AddScoped<IPasswordResetTokenSender, ConsolePasswordResetTokenSender>();
        return services;
    }

    internal static DateTimeZone ResolveInstanceTimeZone(string? timeZoneId)
    {
        if (timeZoneId is null)
            return BclDateTimeZone.ForSystemDefault();

        var provider = DateTimeZoneProviders.Tzdb;
        if (!provider.Ids.Contains(timeZoneId, StringComparer.Ordinal))
            throw new InvalidOperationException("TZ must be a valid IANA time zone identifier, such as Europe/Kyiv.");

        return provider[timeZoneId];
    }
}
