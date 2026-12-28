using Microsoft.Extensions.Logging;
using NSubstitute;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests.Services;

public sealed class ConsolePasswordResetTokenSenderTests
{
    [Fact]
    public async Task SendPasswordResetTokenAsync_OnInformationEnabled_LogsStructuredEmailAndToken()
    {
        // Arrange
        var logger = Substitute.For<ILogger<ConsolePasswordResetTokenSender>>();
        logger.IsEnabled(LogLevel.Information).Returns(true);
        var sut = new ConsolePasswordResetTokenSender(logger);

        // Act
        await sut.SendPasswordResetTokenAsync("member@example.test", "reset-token");

        // Assert
        var call = Assert.Single(logger.ReceivedCalls(), item => item.GetMethodInfo().Name == nameof(ILogger.Log));
        var arguments = call.GetArguments();
        Assert.Equal(LogLevel.Information, arguments[0]);
        Assert.Null(arguments[3]);
        var state = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(arguments[2]);
        Assert.Contains(state, field => field.Key == "Email" && Equals(field.Value, "member@example.test"));
        Assert.Contains(state, field => field.Key == "Token" && Equals(field.Value, "reset-token"));
    }

    [Fact]
    public async Task SendPasswordResetTokenAsync_OnInformationDisabled_DoesNotLog()
    {
        // Arrange
        var logger = Substitute.For<ILogger<ConsolePasswordResetTokenSender>>();
        var sut = new ConsolePasswordResetTokenSender(logger);

        // Act
        await sut.SendPasswordResetTokenAsync("member@example.test", "reset-token");

        // Assert
        logger.Received(1).IsEnabled(LogLevel.Information);
        Assert.DoesNotContain(logger.ReceivedCalls(), call => call.GetMethodInfo().Name == nameof(ILogger.Log));
    }
}
