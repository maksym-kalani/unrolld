using System.Net;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
using Unrolld.Business.Configuration;
using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Services;

internal sealed class BrevoEmailService(IOptionsMonitor<BrevoEmailSettings> settings) : IBrevoEmailService
{
    private static readonly string RecoveryTemplate = LoadRecoveryTemplate();

    /// <inheritdoc />
    public async Task SendAsync(string recipient, string token, CancellationToken ct)
    {
        var options = settings.CurrentValue;
        using var message = CreateMessage(options.Sender, recipient, token);
        using var client = new SmtpClient();
        await client.ConnectAsync(options.Host, options.Port, SecureSocketOptions.StartTls, ct);
        await client.AuthenticateAsync(options.Username!, options.Password!, ct);
        await client.SendAsync(FormatOptions.Default, new SmtpSendRequest(message), ct);
    }

    internal static MimeMessage CreateMessage(string sender, string recipient, string token)
    {
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(sender));
        message.To.Add(MailboxAddress.Parse(recipient));
        message.Subject = "Відновлення доступу до Unrolld";
        var body = new BodyBuilder { TextBody = token };
        using var image = typeof(BrevoEmailService).Assembly
            .GetManifestResourceStream("Unrolld.Business.Templates.unrolld.png")!;
        var logo = body.LinkedResources.Add("unrolld.png", image, new ContentType("image", "png"));
        logo.ContentId = MimeKit.Utils.MimeUtils.GenerateMessageId();
        body.HtmlBody = RecoveryTemplate.Replace("{{LogoId}}", logo.ContentId, StringComparison.Ordinal)
            .Replace("{{RecoveryCode}}", WebUtility.HtmlEncode(token), StringComparison.Ordinal);
        message.Body = body.ToMessageBody();
        return message;
    }

    private static string LoadRecoveryTemplate()
    {
        using var stream = typeof(BrevoEmailService).Assembly
            .GetManifestResourceStream("Unrolld.Business.Templates.PasswordRecovery.html")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
