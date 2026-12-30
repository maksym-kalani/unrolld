using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using Unrolld.Api.Auth;
using Unrolld.Api.Extensions;
using Unrolld.Business.Configuration;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Tests.Extensions;

public sealed class AuthenticationExtensionsTests
{
    [Theory]
    [InlineData("Staging", "123456789012345678901234567dev-key", StringConstants.DevJwtKeyInProduction)]
    [InlineData("Production", "123456789012345678901234567DEV-KEY", StringConstants.DevJwtKeyInProduction)]
    public void AddJwtAuthentication_OnNonDevelopmentMarker_RejectsOptions(
        string environmentName, string key, string message)
    {
        // Arrange
        var services = new ServiceCollection();
        ConfigureJwtSettings(services, key);
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        AuthenticationExtensions.AddJwtAuthentication(services, environment);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(() =>
            provider.GetRequiredService<IOptions<JwtSettings>>().Value);

        // Assert
        Assert.Contains("Jwt:Key", exception.Message, StringComparison.Ordinal);
        Assert.Contains(message, exception.Message, StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("Development", "123456789012345678901234567dev-key")]
    [InlineData("Production", "12345678901234567890123456789012")]
    public void AddJwtAuthentication_OnAcceptedConfiguration_SetsBearerValidationAndChallengeOptions(
        string environmentName, string key)
    {
        // Arrange
        var services = new ServiceCollection();
        ConfigureJwtSettings(services, key);
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.EnvironmentName.Returns(environmentName);
        services.AddLogging();
        services.PostConfigure<JwtSettings>(settings => settings.Issuer = "effective-issuer");

        // Act
        AuthenticationExtensions.AddJwtAuthentication(services, environment);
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
        Assert.Equal(provider.GetRequiredService<IOptions<JwtSettings>>().Value.Issuer, validation.ValidIssuer);
        Assert.Equal("effective-issuer", validation.ValidIssuer);
        Assert.Equal("configured-audience", validation.ValidAudience);
        Assert.Equal(Encoding.UTF8.GetBytes(key), Assert.IsType<SymmetricSecurityKey>(validation.IssuerSigningKey).Key);
        Assert.Equal(SecurityAlgorithms.HmacSha256, Assert.Single(validation.ValidAlgorithms));
        Assert.Equal(TimeSpan.Zero, validation.ClockSkew);
    }

    private static void ConfigureJwtSettings(IServiceCollection services, string key) =>
        services.Configure<JwtSettings>(settings =>
        {
            settings.Key = key;
            settings.Issuer = "configured-issuer";
            settings.Audience = "configured-audience";
        });
}
