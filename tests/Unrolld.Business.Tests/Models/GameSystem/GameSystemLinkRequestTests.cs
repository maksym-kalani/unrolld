using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.GameSystem;

namespace Unrolld.Business.Tests.Models.GameSystem;

public sealed class GameSystemLinkRequestTests
{
    [Fact]
    public void Validate_OnRelativeUrl_RejectsValue()
    {
        var sut = new GameSystemLinkRequest { Name = "Rules", Url = "/relative" };
        var errors = new List<ValidationResult>();

        var valid = Validator.TryValidateObject(sut, new ValidationContext(sut), errors, true);

        Assert.False(valid);
        Assert.NotEmpty(errors);
    }

    [Theory]
    [InlineData("HTTPS://Example.TEST/Rules%20Book?Mode=Full#Intro")]
    [InlineData("http://localhost:8080/rules")]
    public void Validate_OnAbsoluteHttpUrl_PreservesSubmittedText(string url)
    {
        var sut = new GameSystemLinkRequest { Name = "  Reference  ", Url = url };

        var valid = Validator.TryValidateObject(sut, new ValidationContext(sut), [], true);

        Assert.True(valid);
        Assert.Equal("  Reference  ", sut.Name);
        Assert.Equal(url, sut.Url);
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
