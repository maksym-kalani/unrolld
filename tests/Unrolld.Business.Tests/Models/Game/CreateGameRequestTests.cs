using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Game;

namespace Unrolld.Business.Tests.Models.Game;

public sealed class CreateGameRequestTests
{
    [Theory]
    [InlineData(5000, true)]
    [InlineData(5001, false)]
    public void Validate_OnDescriptionBoundary_UsesUtf16Length(int length, bool expected)
    {
        var sut = new CreateGameRequest { Name = "System", Description = new string('d', length - 2) + "😀" };

        Assert.Equal(expected, Validator.TryValidateObject(sut, new ValidationContext(sut), [], true));
    }
}
