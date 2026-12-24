using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.GameSystem;

namespace Unrolld.Business.Tests.Models.GameSystem;

public sealed class UpdateGameSystemRequestTests
{
    [Theory]
    [InlineData(5000, true)]
    [InlineData(5001, false)]
    public void Validate_OnDescriptionBoundary_UsesUtf16Length(int length, bool expected)
    {
        var sut = new UpdateGameSystemRequest { Name = "System", Description = new string('d', length - 2) + "😀" };

        Assert.Equal(expected, Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Validate_OnInvalidNestedLink_RejectsCollection(bool nullElement)
    {
        var sut = new UpdateGameSystemRequest
        {
            Name = "System",
            Links = [new() { Name = "Valid", Url = "https://example.test" },
                nullElement ? null : new() { Name = "Invalid", Url = "/relative" }]
        };

        Assert.False(Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }
}
