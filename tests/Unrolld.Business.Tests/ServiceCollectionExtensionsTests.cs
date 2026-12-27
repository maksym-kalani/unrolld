using NodaTime;

namespace Unrolld.Business.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void ResolveInstanceTimeZone_OnUnsetValue_UsesSystemZone(int month)
    {
        // Arrange
        var timestamp = new DateTimeOffset(2025, month, 1, 0, 0, 0, TimeSpan.Zero);
        var systemZone = TimeZoneInfo.Local;

        // Act
        var zone = ServiceCollectionExtensions.ResolveInstanceTimeZone(null);

        // Assert
        Assert.Equal(systemZone.Id, zone.Id);
        Assert.Equal(systemZone.GetUtcOffset(timestamp), zone.GetUtcOffset(Instant.FromDateTimeOffset(timestamp)).ToTimeSpan());
    }

    [Theory]
    [InlineData("America/Toronto", 1)]
    [InlineData("US/Eastern", 1)]
    [InlineData("Asia/Tokyo", 2)]
    public void ResolveInstanceTimeZone_OnIanaId_UsesConfiguredLocalDate(string id, int expectedDay)
    {
        // Arrange
        var instant = Instant.FromUtc(2025, 1, 2, 2, 0);

        // Act
        var zone = ServiceCollectionExtensions.ResolveInstanceTimeZone(id);

        // Assert
        Assert.Equal(new LocalDate(2025, 1, expectedDay), instant.InZone(zone).Date);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" Europe/Kyiv ")]
    [InlineData("Unknown/Zone")]
    [InlineData("Eastern Standard Time")]
    [InlineData("UTC+02")]
    public void ResolveInstanceTimeZone_OnInvalidValue_ThrowsConfigurationError(string id)
    {
        // Act & Assert
        var exception = Assert.Throws<InvalidOperationException>(() => ServiceCollectionExtensions.ResolveInstanceTimeZone(id));
        Assert.Contains("TZ must be a valid IANA time zone identifier", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("America/Toronto", 2025, 3, 9, 5, 23)]
    [InlineData("America/Toronto", 2025, 11, 2, 4, 25)]
    [InlineData("America/Sao_Paulo", 2018, 11, 4, 3, 23)]
    public void ResolveInstanceTimeZone_OnTransitionDay_UsesLocalDayBoundaries(
        string id, int year, int month, int day, int startHourUtc, int hoursInDay)
    {
        // Arrange
        var date = new LocalDate(year, month, day);

        // Act
        var zone = ServiceCollectionExtensions.ResolveInstanceTimeZone(id);
        var start = zone.AtStartOfDay(date).ToInstant();
        var end = zone.AtStartOfDay(date.PlusDays(1)).ToInstant();

        // Assert
        Assert.Equal(Instant.FromUtc(year, month, day, startHourUtc, 0), start);
        Assert.Equal(Duration.FromHours(hoursInDay), end - start);
    }
}
