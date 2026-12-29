using MimeKit;
using Unrolld.Business.Services;

namespace Unrolld.Business.Tests.Services;

public sealed class BrevoEmailServiceTests
{
    [Fact]
    public void CreateMessage_OnRecoveryToken_UsesProvidedAddressesAndEncodesHtml()
    {
        // Arrange
        const string sender = "recovery@example.test";
        const string recipient = "member@example.test";
        const string token = "code<&>";

        // Act
        using var message = BrevoEmailService.CreateMessage(sender, recipient, token);

        // Assert
        Assert.Equal(sender, Assert.IsType<MailboxAddress>(Assert.Single(message.From)).Address);
        Assert.Equal(recipient, Assert.IsType<MailboxAddress>(Assert.Single(message.To)).Address);
        Assert.Equal(token, message.TextBody);
        Assert.Contains("<code>code&lt;&amp;&gt;</code>", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("{{RecoveryCode}}", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("href=", message.HtmlBody, StringComparison.OrdinalIgnoreCase);
    }
}
