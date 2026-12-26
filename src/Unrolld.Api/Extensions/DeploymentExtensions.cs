using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

namespace Unrolld.Api.Extensions;

public static class DeploymentExtensions
{
    public static void AddRuntimeCredentials(this WebApplicationBuilder builder)
    {
        if (builder.Configuration["UNROLLD_CREDENTIALS_DIRECTORY"] is not { Length: > 0 } directory)
            return;

        builder.Configuration.AddKeyPerFile(directory, optional: false);
        builder.Services.AddDataProtection().SetApplicationName("Unrolld");
    }

    public static void UseTrustedForwardedHeaders(this WebApplication app)
    {
        var addresses = app.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
        if (addresses is not { Length: > 0 })
            return;

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1
        };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        foreach (var address in addresses)
        {
            if (!IPAddress.TryParse(address, out var proxy))
                throw new InvalidOperationException("ForwardedHeaders:KnownProxies must contain only IP addresses.");

            options.KnownProxies.Add(proxy);
        }

        app.UseForwardedHeaders(options);
    }
}
