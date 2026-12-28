using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using Unrolld.Api.Extensions;

namespace Unrolld.Api.Tests.Extensions;

public sealed class SwaggerExtensionsTests
{
    [Fact]
    public void AddSwaggerWithJwt_OnOptionsCallback_DescribesBearerSchemeAndDocumentRequirement()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        SwaggerExtensions.AddSwaggerWithJwt(services);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<SwaggerGenOptions>>().Value.SwaggerGeneratorOptions;
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents { SecuritySchemes = options.SecuritySchemes }
        };
        var requirement = Assert.Single(options.SecurityRequirements)(document);

        // Assert
        var scheme = Assert.IsType<OpenApiSecurityScheme>(options.SecuritySchemes["Bearer"]);
        Assert.Equal("Authorization", scheme.Name);
        Assert.Equal(SecuritySchemeType.Http, scheme.Type);
        Assert.Equal("bearer", scheme.Scheme);
        Assert.Equal("JWT", scheme.BearerFormat);
        Assert.Equal(ParameterLocation.Header, scheme.In);
        var entry = Assert.Single(requirement);
        Assert.Equal("Bearer", entry.Key.Reference.Id);
        Assert.Empty(entry.Value);
    }
}
