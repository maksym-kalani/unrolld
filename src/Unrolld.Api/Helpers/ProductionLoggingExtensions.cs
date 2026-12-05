using Unrolld.Api.Logging;

namespace Unrolld.Api.Helpers;

public static class ProductionLoggingExtensions
{
    public static void AddProductionConsoleLogging(this WebApplicationBuilder builder)
    {
        if (!builder.Environment.IsProduction())
            return;

        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(options => options.FormatterName = RedactingConsoleFormatter.FormatterName)
            .AddConsoleFormatter<RedactingConsoleFormatter, RedactingConsoleFormatterOptions>();
    }
}
