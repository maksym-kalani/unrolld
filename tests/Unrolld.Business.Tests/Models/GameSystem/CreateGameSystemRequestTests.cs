using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.GameSystem;

namespace Unrolld.Business.Tests.Models.GameSystem;

public sealed class CreateGameSystemRequestTests
{
    [Theory]
    [InlineData(5000, true)]
    [InlineData(5001, false)]
    public void Validate_OnDescriptionBoundary_UsesUtf16Length(int length, bool expected)
    {
        var sut = new CreateGameSystemRequest { Name = "System", Description = new string('d', length - 2) + "😀" };

        Assert.Equal(expected, Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }
}
