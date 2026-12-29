using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Business.Services;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class ConsolePasswordResetTokenSenderTests
{
    [Fact]
    public async Task SendPasswordResetTokenAsync_OnValidRecipient_LogsFallbackEvent()
    {
        // Arrange
        var logger = Substitute.For<ILogger<ConsolePasswordResetTokenSender>>();
        var sut = new ConsolePasswordResetTokenSender(logger);

        // Act
        await sut.SendPasswordResetTokenAsync(new User { Email = "member@example.test" }, "reset-token", DateTime.UtcNow.AddHours(1));

        // Assert
        var call = Assert.Single(logger.ReceivedCalls(), item => item.GetMethodInfo().Name == nameof(ILogger.Log));
        var arguments = call.GetArguments();
        Assert.Equal(LogLevel.Warning, arguments[0]);
        Assert.Equal(ConsolePasswordResetTokenSender.FallbackEvent, arguments[1]);
        Assert.Null(arguments[3]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        Assert.Contains(state, field => field.Key == "Email" && Equals(field.Value, "member@example.test"));
        Assert.Contains(state, field => field.Key == "Token" && Equals(field.Value, "reset-token"));
    }

    [Fact]
    public async Task SendPasswordResetTokenAsync_OnCancellation_DoesNotLog()
    {
        // Arrange
        var logger = Substitute.For<ILogger<ConsolePasswordResetTokenSender>>();
        var sut = new ConsolePasswordResetTokenSender(logger);

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.SendPasswordResetTokenAsync(new User { Email = "member@example.test" }, "reset-token",
                DateTime.UtcNow.AddHours(1), new CancellationToken(true)));
        Assert.Empty(logger.ReceivedCalls());
    }
}
