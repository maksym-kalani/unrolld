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
        Assert.Equal("Відновлення доступу до Unrolld", message.Subject);
        Assert.Equal(token, message.TextBody);
        var logo = Assert.Single(message.BodyParts.OfType<MimePart>(), part => part.ContentType.MimeType == "image/png");
        Assert.Contains($"src=\"cid:{logo.ContentId}\"", message.HtmlBody, StringComparison.Ordinal);
        using var image = new MemoryStream();
        logo.Content!.DecodeTo(image);
        Assert.True(image.Length > 0);
        Assert.DoesNotContain("http", message.HtmlBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<code>code&lt;&amp;&gt;</code>", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("{{RecoveryCode}}", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("href=", message.HtmlBody, StringComparison.OrdinalIgnoreCase);
    }
}
