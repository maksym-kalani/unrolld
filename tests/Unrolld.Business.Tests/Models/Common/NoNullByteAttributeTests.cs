using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Tests.Models.Common;

public sealed class NoNullByteAttributeTests
{
    private readonly NoNullByteAttribute sut = new();

    [Theory]
    [InlineData("abcdef", true)]
    [InlineData("abc\0def", false)]
    [InlineData(null, true)]
    public void IsValid_OnText_RejectsOnlyNullBytes(string? value, bool expected)
    {
        // Act
        var valid = sut.IsValid(value);

        // Assert
        Assert.Equal(expected, valid);
    }

    [Fact]
    public void IsValid_OnNonStringValue_AcceptsValue()
    {
        // Act
        var valid = sut.IsValid(42);

        // Assert
        Assert.True(valid);
    }
}
