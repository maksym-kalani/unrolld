using Microsoft.Extensions.Options;
using MimeKit;
using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Configuration;

public sealed class BrevoEmailSettings
{
    public const string SectionName = "Email:Brevo";

    public bool Enabled { get; set; }
    public string Sender { get; set; } = "no-reply@unrolld.app";
    public string Host { get; set; } = "smtp-relay.brevo.com";
    public int Port { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? UsernameFile { get; set; }
    public string? PasswordFile { get; set; }

    internal void Resolve(IFileSystem fileSystem)
    {
        if (!Enabled)
            return;

        if (!MailboxAddress.TryParse(Sender, out var address) || address.Address != Sender)
            throw InvalidSetting(nameof(Sender), "The sender must be an email address.");
        if (Uri.CheckHostName(Host) == UriHostNameType.Unknown)
            throw InvalidSetting(nameof(Host), "The relay must have a valid host name or IP address.");
        if (Port is < 1 or > 65535)
            throw InvalidSetting(nameof(Port), "The relay port must be from 1 to 65535.");

        Username = ResolveCredential(Username, UsernameFile, nameof(Username), fileSystem);
        Password = ResolveCredential(Password, PasswordFile, nameof(Password), fileSystem);
    }

    private static string ResolveCredential(string? value, string? path, string input, IFileSystem fileSystem)
    {
        if (value is not null && path is not null)
            throw InvalidSetting(input, "Supply either a value or a file, not both.");

        if (path is not null)
        {
            try
            {
                using var reader = new StreamReader(fileSystem.OpenRead(path));
                value = reader.ReadToEnd().TrimEnd('\r', '\n');
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                throw InvalidSetting(input, "The credential file cannot be read.");
            }
        }

        if (string.IsNullOrWhiteSpace(value))
            throw InvalidSetting(input, "The credential is required and cannot be blank.");

        return value;
    }

    private static OptionsValidationException InvalidSetting(string input, string message) =>
        new(Options.DefaultName, typeof(BrevoEmailSettings), [$"{SectionName}:{input}: {message}"]);
}
