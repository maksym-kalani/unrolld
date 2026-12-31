using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Api.Extensions;

namespace Unrolld.Api.Tests.Extensions;

public sealed class RateLimitingExtensionsTests
{
    [Fact]
    public async Task AddAuthRateLimiting_OnRejectionCallback_WritesRateLimitProblem()
    {
        // Arrange
        var services = new ServiceCollection();
        using var output = new MemoryStream();
        var context = new DefaultHttpContext { TraceIdentifier = "rate-limit-trace" };
        context.Response.Body = output;
        using var lease = Substitute.For<RateLimitLease>();
        using var cancellation = new CancellationTokenSource();

        // Act
        RateLimitingExtensions.AddAuthRateLimiting(services);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
        Assert.NotNull(options.OnRejected);
        await options.OnRejected(new OnRejectedContext { HttpContext = context, Lease = lease }, cancellation.Token);

        // Assert
        Assert.Equal(429, options.RejectionStatusCode);
        Assert.Equal(429, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        using var problem = JsonDocument.Parse(output.ToArray());
        Assert.Equal(429, problem.RootElement.GetProperty("status").GetInt32());
        Assert.Equal("Too Many Requests", problem.RootElement.GetProperty("title").GetString());
        Assert.Equal("rate-limit-trace", problem.RootElement.GetProperty("traceId").GetString());
    }
}
