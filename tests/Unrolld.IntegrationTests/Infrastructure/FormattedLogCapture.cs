using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Unrolld.IntegrationTests.Infrastructure;

internal sealed class FormattedLogCapture(
    IEnumerable<ConsoleFormatter> formatters,
    IOptions<ConsoleLoggerOptions> options) : ILoggerProvider, ISupportExternalScope
{
    private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();
    public ConcurrentQueue<string> Lines { get; } = new();
    public string FormatterName { get; } = options.Value.FormatterName ?? ConsoleFormatterNames.Simple;

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new FormattedLogger(this, categoryName,
        formatters.Single(formatter => formatter.Name == FormatterName));

    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

    /// <inheritdoc />
    public void Dispose() { }

    private sealed class FormattedLogger(FormattedLogCapture capture, string category, ConsoleFormatter consoleFormatter) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => capture._scopes.Push(state);

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            using var writer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            var entry = new LogEntry<TState>(logLevel, category, eventId, state, exception, formatter);
            consoleFormatter.Write(entry, capture._scopes, writer);
            capture.Lines.Enqueue(writer.ToString());
        }
    }
}
