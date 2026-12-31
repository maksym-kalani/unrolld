using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Unrolld.Business.Configuration;
using Unrolld.Business.Constants;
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
        services.AddOptions<JwtSettings>()
            .Configure(options => options.Bind(configuration.GetSection(JwtSettings.SectionName)))
            .Validate(settings => Encoding.UTF8.GetByteCount(settings.Key) >= 32,
                $"Jwt:Key: {StringConstants.JwtKeyTooShort}")
            .Validate(settings => settings.AccessTokenExpirationMinutes > 0,
                "Jwt:AccessTokenExpirationMinutes: The lifetime must be positive.")
            .Validate(settings => settings.RefreshTokenExpirationDays > 0,
                "Jwt:RefreshTokenExpirationDays: The lifetime must be positive.")
            .Validate(settings => settings.HasUsableAccessTokenExpiry(),
                "Jwt:AccessTokenExpirationMinutes: The lifetime exceeds the supported date range.")
            .Validate(settings => settings.HasUsableRefreshTokenExpiry(),
                "Jwt:RefreshTokenExpirationDays: The lifetime exceeds the supported date range.")
            .ValidateOnStart();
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
        services.AddScoped<IRecapService, RecapService>();
        services.AddOptions<BrevoEmailSettings>()
            .Configure(options =>
            {
                var section = configuration.GetSection(BrevoEmailSettings.SectionName);
                options.Enabled = section.GetValue<bool>(nameof(BrevoEmailSettings.Enabled));
                if (options.Enabled)
                    section.Bind(options);
            })
            .PostConfigure<IFileSystem>((options, fileSystem) => options.Resolve(fileSystem))
            .ValidateOnStart();
        services.AddScoped<IQueuedEmailService, QueuedEmailService>();
        services.AddScoped<IBrevoEmailService, BrevoEmailService>();
        services.AddScoped<IPasswordResetTokenSender>(provider =>
            provider.GetRequiredService<IOptionsMonitor<BrevoEmailSettings>>().CurrentValue.Enabled
                ? ActivatorUtilities.CreateInstance<EmailPasswordResetTokenService>(provider)
                : ActivatorUtilities.CreateInstance<ConsolePasswordResetTokenSender>(provider));
        return services;
    }
}
