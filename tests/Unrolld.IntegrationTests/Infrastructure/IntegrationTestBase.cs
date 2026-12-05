using Xunit;

namespace Unrolld.IntegrationTests.Infrastructure;

public abstract class IntegrationTestBase : IAsyncLifetime, IAsyncDisposable
{
    private protected IntegrationEnvironment Environment { get; } = new();

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        ConfigureEnvironment();
        await Environment.InitializeAsync();
    }

    protected virtual void ConfigureEnvironment() { }

    /// <inheritdoc />
    public Task DisposeAsync() => ((IAsyncDisposable)this).DisposeAsync().AsTask();

    /// <inheritdoc />
    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        await Environment.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
