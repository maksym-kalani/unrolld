using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests.Services;

public sealed class ConsoleNotificationServiceTests
{
    [Fact]
    public async Task SendPasswordResetTokenAsync_OnRequest_DoesNotLogRecoveryProof()
    {
        // Arrange
        var logger = Substitute.For<ILogger<ConsoleNotificationService>>();
        logger.IsEnabled(LogLevel.Information).Returns(true);
        var sut = new ConsoleNotificationService(logger);
        string proof = Guid.NewGuid().ToString("N");

        // Act
        await sut.SendPasswordResetTokenAsync("recipient@example.test", proof);

        // Assert
        var log = Assert.Single(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log));
        Assert.False(log.GetArguments()[2]!.ToString()!.Contains(proof, StringComparison.Ordinal));
    }
}
