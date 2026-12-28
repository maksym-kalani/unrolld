using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using Unrolld.Api.Auth;
using Unrolld.Api.Extensions;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Tests.Extensions;

public sealed class AuthenticationExtensionsTests
{
    [Theory]
    [InlineData("Production", "1234567890123456789012345678901", StringConstants.JwtKeyTooShort)]
    [InlineData("Staging", "dev-key", StringConstants.JwtKeyTooShort)]
    [InlineData("Production", "123456789012345678901234567DEV-KEY", StringConstants.DevJwtKeyInProduction)]
    public void AddJwtAuthentication_OnUnsafeNonDevelopmentKey_ThrowsConfigurationError(
        string environmentName, string key, string message)
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = CreateConfiguration(key);
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);

        // Act
        var exception = Assert.Throws<InvalidOperationException>(() =>
            AuthenticationExtensions.AddJwtAuthentication(services, configuration, environment));

        // Assert
        Assert.Equal(message, exception.Message);
    }

    [Theory]
    [InlineData("Development", "dev-key")]
    [InlineData("Production", "12345678901234567890123456789012")]
    public void AddJwtAuthentication_OnAcceptedConfiguration_SetsBearerValidationAndChallengeOptions(
        string environmentName, string key)
    {
        // Arrange
        var services = new ServiceCollection();
        var configuration = CreateConfiguration(key);
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);

        // Act
        AuthenticationExtensions.AddJwtAuthentication(services, configuration, environment);
        using var provider = services.BuildServiceProvider();
        var authentication = provider.GetRequiredService<IOptions<AuthenticationOptions>>().Value;
        var bearer = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

        // Assert
        Assert.Equal(JwtBearerDefaults.AuthenticationScheme, authentication.DefaultAuthenticateScheme);
        Assert.Equal(JwtBearerDefaults.AuthenticationScheme, authentication.DefaultChallengeScheme);
        Assert.False(bearer.MapInboundClaims);
        Assert.Equal(typeof(ProblemDetailsJwtBearerEvents), bearer.EventsType);
        var validation = bearer.TokenValidationParameters;
        Assert.Equal(JwtRegisteredClaimNames.Sub, validation.NameClaimType);
        Assert.True(validation.ValidateIssuer);
        Assert.True(validation.ValidateAudience);
        Assert.True(validation.ValidateLifetime);
        Assert.True(validation.ValidateIssuerSigningKey);
        Assert.Equal("configured-issuer", validation.ValidIssuer);
        Assert.Equal("configured-audience", validation.ValidAudience);
        Assert.Equal(Encoding.UTF8.GetBytes(key), Assert.IsType<SymmetricSecurityKey>(validation.IssuerSigningKey).Key);
        Assert.Equal(SecurityAlgorithms.HmacSha256, Assert.Single(validation.ValidAlgorithms));
        Assert.Equal(TimeSpan.Zero, validation.ClockSkew);
    }

    private static IConfigurationRoot CreateConfiguration(string key) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = key,
            ["Jwt:Issuer"] = "configured-issuer",
            ["Jwt:Audience"] = "configured-audience"
        }).Build();
}
