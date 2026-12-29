using System.Text;
using Microsoft.Extensions.Options;
using NSubstitute;
using Unrolld.Business.Configuration;
using Unrolld.Business.Interfaces;

namespace Unrolld.Business.Tests.Configuration;

public sealed class BrevoEmailSettingsTests
{
    [Fact]
    public void Resolve_OnDisabled_DoesNotOpenCredentialFiles()
    {
        // Arrange
        var fileSystem = Substitute.For<IFileSystem>();
        var sut = new BrevoEmailSettings { UsernameFile = "/missing/user", PasswordFile = "/missing/password" };

        // Act
        sut.Resolve(fileSystem);

        // Assert
        Assert.Empty(fileSystem.ReceivedCalls());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Resolve_OnEnabled_ResolvesEachInputIndependently(bool usernameFile, bool passwordFile)
    {
        // Arrange
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.OpenRead("/runtime/user").Returns(_ => new MemoryStream(Encoding.UTF8.GetBytes("example-user\n")));
        fileSystem.OpenRead("/runtime/password").Returns(_ => new MemoryStream(Encoding.UTF8.GetBytes("example-password \r\n")));
        var sut = new BrevoEmailSettings
        {
            Enabled = true,
            Username = usernameFile ? null : "example-user",
            UsernameFile = usernameFile ? "/runtime/user" : null,
            Password = passwordFile ? null : "example-password ",
            PasswordFile = passwordFile ? "/runtime/password" : null,
        };

        // Act
        sut.Resolve(fileSystem);

        // Assert
        Assert.Equal("no-reply@unrolld.app", sut.Sender);
        Assert.Equal("smtp-relay.brevo.com", sut.Host);
        Assert.Equal(587, sut.Port);
        Assert.Equal("example-user", sut.Username);
        Assert.True(sut.Password == "example-password ");
        fileSystem.Received(usernameFile ? 1 : 0).OpenRead("/runtime/user");
        fileSystem.Received(passwordFile ? 1 : 0).OpenRead("/runtime/password");
    }

    [Theory]
    [InlineData("value-canary", "/path-canary", "value or a file")]
    [InlineData(" ", null, "cannot be blank")]
    [InlineData(null, null, "cannot be blank")]
    [InlineData(null, "/blank", "cannot be blank")]
    [InlineData(null, "/path-canary", "cannot be read")]
    public void Resolve_OnInvalidEnabledPassword_RejectsWithoutSecrets(string? value, string? path, string reason)
    {
        // Arrange
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.OpenRead("/blank").Returns(_ => new MemoryStream(Encoding.UTF8.GetBytes("\n")));
        fileSystem.OpenRead("/path-canary").Returns(_ => throw new UnauthorizedAccessException("file-error-canary"));
        var sut = new BrevoEmailSettings
        {
            Enabled = true,
            Username = "user-canary",
            Password = value,
            PasswordFile = path,
        };

        // Act
        var error = Assert.Throws<OptionsValidationException>(() => sut.Resolve(fileSystem));

        // Assert
        Assert.Contains("Email:Brevo:Password", error.Message);
        Assert.Contains(reason, error.Message);
        Assert.DoesNotContain("canary", error.ToString());
    }

    [Theory]
    [InlineData("not-an-address", "relay.example.test", 2525, "Sender")]
    [InlineData("recovery@example.test", "https://relay.example.test", 2525, "Host")]
    [InlineData("recovery@example.test", "relay.example.test", 0, "Port")]
    [InlineData("recovery@example.test", "relay.example.test", 65536, "Port")]
    public void Resolve_OnInvalidRelaySetting_RejectsWithoutReadingFiles(string sender, string host, int port, string key)
    {
        // Arrange
        var fileSystem = Substitute.For<IFileSystem>();
        var sut = new BrevoEmailSettings { Enabled = true, Sender = sender, Host = host, Port = port, PasswordFile = "/runtime/password" };

        // Act
        var error = Assert.Throws<OptionsValidationException>(() => sut.Resolve(fileSystem));

        // Assert
        Assert.Contains($"Email:Brevo:{key}", error.Message);
        Assert.Empty(fileSystem.ReceivedCalls());
    }
}
