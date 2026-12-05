using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Unrolld.IntegrationTests.Infrastructure;

internal sealed class ApiFactory(
    IReadOnlyDictionary<string, string?> settings,
    string keyDirectory,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    /// <inheritdoc />
    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration => configuration.AddInMemoryCollection(settings));
        var host = builder.Build();
        try
        {
            host.Start();
            return host;
        }
        catch (Exception startupException)
        {
            try
            {
                host.Dispose();
            }
            catch (Exception cleanupException)
            {
                throw new AggregateException("API startup and cleanup failed.",
                    startupException, cleanupException);
            }

            throw;
        }
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory))
                .SetApplicationName(settings["Jwt:Issuer"]!);
            configureServices?.Invoke(services);
        });
    }
}
