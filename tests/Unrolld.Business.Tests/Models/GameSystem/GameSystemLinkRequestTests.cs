using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.GameSystem;

namespace Unrolld.Business.Tests.Models.GameSystem;

public sealed class GameSystemLinkRequestTests
{
    [Theory]
    [InlineData(null, "https://example.test")]
    [InlineData("   ", "https://example.test")]
    [InlineData("Name\0", "https://example.test")]
    [InlineData("Name", null)]
    [InlineData("Name", "https://example.test\0")]
    public void Validate_OnInvalidFields_RejectsValue(string? name, string? url)
    {
        var sut = new GameSystemLinkRequest { Name = name!, Url = url! };

        Assert.False(Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }

    [Fact]
    public void Validate_OnAbsoluteUrl_PreservesSubmittedText()
    {
        const string url = "HTTPS://Example.TEST/Rules%20Book?Mode=Full#Intro";
        var sut = new GameSystemLinkRequest { Name = "  Reference  ", Url = url };

        Assert.True(Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
        Assert.Equal("  Reference  ", sut.Name);
        Assert.Equal(url, sut.Url);
    }

    [Theory]
    [InlineData("ftp://example.test")]
    [InlineData("https://")]
    public void Validate_OnStandardUrlPrefix_AcceptsValue(string url)
    {
        var sut = new GameSystemLinkRequest { Name = "Reference", Url = url };

        Assert.True(Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }

    [Theory]
    [InlineData("relative/path")]
    [InlineData("mailto:reader@example.test")]
    public void Validate_OnRelativeOrUnsupportedPrefix_RejectsValue(string url)
    {
        var sut = new GameSystemLinkRequest { Name = "Reference", Url = url };

        Assert.False(Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }

    [Fact]
    public void Validate_OnMaximumLengths_AcceptsValue()
    {
        var sut = new GameSystemLinkRequest
        {
            Name = new string('n', 198) + "😀",
            Url = "https://example.test/" + new string('u', 2000 - "https://example.test/".Length)
        };

        Assert.True(Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }
}
