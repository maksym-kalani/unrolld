using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NodaTime;
using NSubstitute;
using Unrolld.Business.Configuration;
using Unrolld.Business.Helpers;
using Unrolld.Business.Interfaces;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void ResolveInstanceTimeZone_OnUnsetValue_UsesSystemZone(int month)
    {
        // Arrange
        var timestamp = new DateTimeOffset(2025, month, 1, 0, 0, 0, TimeSpan.Zero);
        var systemZone = TimeZoneInfo.Local;

        // Act
        var zone = ServiceCollectionExtensions.ResolveInstanceTimeZone(null);

        // Assert
        Assert.Equal(systemZone.Id, zone.Id);
        Assert.Equal(systemZone.GetUtcOffset(timestamp), zone.GetUtcOffset(Instant.FromDateTimeOffset(timestamp)).ToTimeSpan());
    }

    [Theory]
    [InlineData("America/Toronto", 1)]
    [InlineData("US/Eastern", 1)]
    [InlineData("Asia/Tokyo", 2)]
    public void ResolveInstanceTimeZone_OnIanaId_UsesConfiguredLocalDate(string id, int expectedDay)
    {
        // Arrange
        var instant = Instant.FromUtc(2025, 1, 2, 2, 0);

        // Act
        var zone = ServiceCollectionExtensions.ResolveInstanceTimeZone(id);

        // Assert
        Assert.Equal(new LocalDate(2025, 1, expectedDay), instant.InZone(zone).Date);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" Europe/Kyiv ")]
    [InlineData("Unknown/Zone")]
    [InlineData("Eastern Standard Time")]
    [InlineData("UTC+02")]
    public void ResolveInstanceTimeZone_OnInvalidValue_ThrowsConfigurationError(string id)
    {
        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => ServiceCollectionExtensions.ResolveInstanceTimeZone(id));
        Assert.Contains("TZ must be a valid IANA time zone identifier", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddBusiness_OnDefaultsOrOverrides_RegistersContractsAndBindsConfiguration(bool overrides)
    {
        // Arrange
        var services = new ServiceCollection();
        var clock = Substitute.For<TimeProvider>();
        var fileSystem = Substitute.For<IFileSystem>();
        if (overrides)
        {
            services.AddSingleton(clock);
            services.AddSingleton(fileSystem);
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "issuer",
            ["Jwt:AccessTokenExpirationMinutes"] = "3",
            ["FileStorage:RootPath"] = "/configured/uploads",
        }).Build();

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
        Assert.Equal(3, jwt.AccessTokenExpirationMinutes);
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
            [typeof(IPasswordResetTokenSender)] = typeof(ConsolePasswordResetTokenSender),
        };
        foreach (var (contract, implementation) in contracts)
        {
            var descriptor = Assert.Single(services, item => item.ServiceType == contract);
            Assert.Equal(implementation, descriptor.ImplementationType);
            Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        }
    }
}
