using System.IdentityModel.Tokens.Jwt;
using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Unrolld.Api.Auth;
using Unrolld.Business.Configuration;
using Unrolld.Business.Constants;
using Unrolld.Business.Interfaces;

namespace Unrolld.Api.Extensions;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddJwtAuthentication(
        this IServiceCollection services,
        IWebHostEnvironment environment)
    {
        services.AddOptions<JwtSettings>()
            .Validate(settings => environment.IsDevelopment()
                || !settings.Key.Contains("dev-key", StringComparison.OrdinalIgnoreCase),
                $"Jwt:Key: {StringConstants.DevJwtKeyInProduction}");

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
            {
                var jwtSettings = jwtOptions.Value;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    NameClaimType = JwtRegisteredClaimNames.Sub,
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtSettings.Issuer,
                    ValidAudience = jwtSettings.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Key)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.Zero
                };

                options.EventsType = typeof(ProblemDetailsJwtBearerEvents);
            });

        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
            {
                options.Cookie.SecurePolicy = environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromDays(jwtOptions.Value.RefreshTokenExpirationDays);
                options.SlidingExpiration = false;
                options.Events.OnValidatePrincipal = async context =>
                {
                    await SecurityStampValidator.ValidatePrincipalAsync(context);
                    context.ShouldRenew = false;
                };
            });

        services.AddScoped<ProblemDetailsJwtBearerEvents>();
        services.AddHttpContextAccessor();
        services.AddScoped<IAuthContext, AuthContext>();

        return services;
    }
}
