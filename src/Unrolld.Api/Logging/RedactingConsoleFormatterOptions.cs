using Microsoft.Extensions.Logging.Console;

namespace Unrolld.Api.Logging;

public sealed class RedactingConsoleFormatterOptions : ConsoleFormatterOptions
{
    public string[] AdditionalSecretProperties { get; set; } = [];
}
