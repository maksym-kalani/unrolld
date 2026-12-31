using System.Globalization;
using Unrolld.Business.Helpers;

namespace Unrolld.Business.Tests.Helpers;

public sealed class PostgresLikePatternTests
{
    [Theory]
    [InlineData(null, "en-US", null)]
    [InlineData("", "en-US", null)]
    [InlineData(" \t\r\n", "en-US", null)]
    [InlineData(@" O'BRIEN%_\ ", "en-US", @"% o'brien\%\_\\ %")]
    [InlineData("I", "tr-TR", "%ı%")]
    public void ForLiteralSubstring_OnSearchText_BuildsExpectedPattern(string? input, string culture, string? expected)
    {
        // Arrange
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

            // Act
            var pattern = PostgresLikePattern.ForLiteralSubstring(input);

            // Assert
            Assert.Equal(expected, pattern);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }
}
