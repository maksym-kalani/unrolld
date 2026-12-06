using Microsoft.Extensions.Logging;

namespace Unrolld.IntegrationTests;

internal sealed class NotificationLogFault : ILoggerProvider
{
    public bool Enabled { get; set; }
    public int Failures { get; private set; }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new FaultLogger(this, categoryName);

    /// <inheritdoc />
    public void Dispose() { }

    private sealed class FaultLogger(NotificationLogFault owner, string category) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (owner.Enabled && category.EndsWith("ConsoleNotificationService", StringComparison.Ordinal))
            {
                owner.Failures++;
                throw new InvalidOperationException("injected-notification-failure");
            }
        }
    }
}
