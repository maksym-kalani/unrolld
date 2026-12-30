using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NodaTime;
using NSubstitute;
using Unrolld.Business.Configuration;
using Unrolld.Business.Extensions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;
using Unrolld.Data;

namespace Unrolld.Business.Tests.Extensions;

public sealed class ServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddBusiness_OnDefaultsOrOverrides_RegistersContractsAndBindsConfiguration(bool overrides)
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<AppDbContext>(_ => MockDbContext.Create());
        services.AddSingleton(Substitute.For<IDataProtectionProvider>());
        var clock = Substitute.For<TimeProvider>();
        var fileSystem = Substitute.For<IFileSystem>();
        if (overrides)
        {
            services.AddSingleton(clock);
            services.AddSingleton(fileSystem);
        }
        var values = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = new string('k', 32),
            ["Jwt:Issuer"] = "issuer",
            ["FileStorage:RootPath"] = "/configured/uploads",
        };
        if (overrides)
        {
            values["Jwt:AccessTokenExpirationMinutes"] = "3";
            values["Jwt:RefreshTokenExpirationDays"] = "10";
            values["Email:Brevo:Enabled"] = "true";
            values["Email:Brevo:Username"] = "test-user";
            values["Email:Brevo:Password"] = "test-password";
            values["Email:Brevo:Sender"] = "recovery@example.test";
            values["Email:Brevo:Host"] = "relay.example.test";
            values["Email:Brevo:Port"] = "2525";
        }
        else
        {
            values["Email:Brevo:Enabled"] = "false";
            values["Email:Brevo:Port"] = "";
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        // Act
        var result = services.AddBusiness(configuration, "Asia/Tokyo");

        // Assert
        Assert.Same(services, result);
        using var provider = services.BuildServiceProvider();
        Assert.Equal("Asia/Tokyo", provider.GetRequiredService<DateTimeZone>().Id);
        Assert.Same(overrides ? clock : TimeProvider.System, provider.GetRequiredService<TimeProvider>());
        var fileDescriptor = Assert.Single(services, item => item.ServiceType == typeof(IFileSystem));
        Assert.Equal(ServiceLifetime.Singleton, fileDescriptor.Lifetime);
        if (overrides)
            Assert.Same(fileSystem, fileDescriptor.ImplementationInstance);
        else
            Assert.Equal(typeof(FileSystemHelper), fileDescriptor.ImplementationType);
        var jwt = provider.GetRequiredService<IOptions<JwtSettings>>().Value;
        Assert.Equal("issuer", jwt.Issuer);
        Assert.Equal(overrides ? 3 : 15, jwt.AccessTokenExpirationMinutes);
        Assert.Equal(overrides ? 10 : 7, jwt.RefreshTokenExpirationDays);
        Assert.Equal("/configured/uploads", provider.GetRequiredService<IOptions<StoredFileSettings>>().Value.RootPath);
        Dictionary<Type, Type> contracts = new()
        {
            [typeof(IStoredFileService)] = typeof(StoredFileService),
            [typeof(IGameService)] = typeof(GameService),
            [typeof(ICampaignService)] = typeof(CampaignService),
            [typeof(IReviewService)] = typeof(ReviewService),
            [typeof(IAuthService)] = typeof(AuthService),
            [typeof(IBansService)] = typeof(BansService),
            [typeof(IUsersService)] = typeof(UsersService),
            [typeof(INotificationsService)] = typeof(NotificationsService),
            [typeof(IBrevoEmailService)] = typeof(BrevoEmailService),
            [typeof(IQueuedEmailService)] = typeof(QueuedEmailService),
        };
        foreach (var (contract, implementation) in contracts)
        {
            var descriptor = Assert.Single(services, item => item.ServiceType == contract);
            Assert.Equal(implementation, descriptor.ImplementationType);
            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        }
        using var scope = provider.CreateScope();
        Assert.IsType(overrides ? typeof(EmailPasswordResetTokenService) : typeof(ConsolePasswordResetTokenSender),
            scope.ServiceProvider.GetRequiredService<IPasswordResetTokenSender>());
        var brevo = provider.GetRequiredService<IOptionsMonitor<BrevoEmailSettings>>().CurrentValue;
        Assert.Equal(overrides ? "recovery@example.test" : "no-reply@unrolld.app", brevo.Sender);
        Assert.Equal(overrides ? "relay.example.test" : "smtp-relay.brevo.com", brevo.Host);
        Assert.Equal(overrides ? 2525 : 587, brevo.Port);
    }
}
