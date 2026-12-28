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
