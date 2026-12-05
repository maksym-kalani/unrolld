using System.Reflection;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("Unrolld.IntegrationTests.IntegrationTestFramework", "Unrolld.IntegrationTests")]

namespace Unrolld.IntegrationTests;

public sealed class IntegrationTestFramework(IMessageSink messageSink) : XunitTestFramework(messageSink)
{
    /// <inheritdoc />
    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName assemblyName) =>
        new Executor(assemblyName, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(
        AssemblyName assemblyName,
        ISourceInformationProvider sourceInformationProvider,
        IMessageSink diagnosticMessageSink)
        : XunitTestFrameworkExecutor(assemblyName, sourceInformationProvider, diagnosticMessageSink)
    {
        /// <inheritdoc />
        protected override async void RunTestCases(
            IEnumerable<IXunitTestCase> testCases,
            IMessageSink executionMessageSink,
            ITestFrameworkExecutionOptions executionOptions)
        {
            using var runner = new AssemblyRunner(
                TestAssembly, testCases, DiagnosticMessageSink, executionMessageSink, executionOptions);
            await runner.RunAsync();
        }
    }

    private sealed class AssemblyRunner(
        ITestAssembly testAssembly,
        IEnumerable<IXunitTestCase> testCases,
        IMessageSink diagnosticMessageSink,
        IMessageSink executionMessageSink,
        ITestFrameworkExecutionOptions executionOptions)
        : XunitTestAssemblyRunner(testAssembly, testCases, diagnosticMessageSink, executionMessageSink, executionOptions)
    {
        private Exception? _cleanupException;

        /// <inheritdoc />
        protected override async Task<RunSummary> RunTestCollectionsAsync(
            IMessageBus messageBus, CancellationTokenSource cancellationTokenSource)
        {
            var postgres = new PostgresRun();
            try
            {
                await Aggregator.RunAsync(postgres.InitializeAsync);
                var summary = await base.RunTestCollectionsAsync(messageBus, cancellationTokenSource);
                postgres.PreserveDiagnostics |= summary.Failed > 0;
                return summary;
            }
            finally
            {
                try
                {
                    await postgres.DisposeAsync();
                }
                catch (Exception exception)
                {
                    _cleanupException = exception;
                }
            }
        }

        /// <inheritdoc />
        protected override async Task BeforeTestAssemblyFinishedAsync()
        {
            await base.BeforeTestAssemblyFinishedAsync();
            if (_cleanupException is not null)
            {
                Aggregator.Add(_cleanupException);
            }
        }
    }
}
