using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Unrolld.IntegrationTests;

internal sealed class LogCapture : ILoggerProvider
{
    public ConcurrentQueue<CapturedLog> Entries { get; } = new();

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, Entries);

    /// <inheritdoc />
    public void Dispose() { }

    private sealed class CaptureLogger(string category, ConcurrentQueue<CapturedLog> entries) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(new CapturedLog(category, logLevel, formatter(state, exception), exception,
                state is IEnumerable<KeyValuePair<string, object?>> properties ? properties.ToArray() : []));
    }
}

internal sealed class CapturedLog(string category, LogLevel level, string message, Exception? exception,
    IReadOnlyList<KeyValuePair<string, object?>> state)
{
    public string Category { get; } = category;
    public LogLevel Level { get; } = level;
    public string Message { get; } = message;
    public Exception? Exception { get; } = exception;
    public IReadOnlyList<KeyValuePair<string, object?>> State { get; } = state;
}
