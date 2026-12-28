using NodaTime;
using Unrolld.Business.Helpers;

namespace Unrolld.Business.Tests.Helpers;

public sealed class InstanceCalendarHelperTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void ResolveInstanceTimeZone_OnUnsetValue_UsesSystemZone(int month)
    {
        var timestamp = new DateTimeOffset(2025, month, 1, 0, 0, 0, TimeSpan.Zero);
        var systemZone = TimeZoneInfo.Local;

        var zone = InstanceCalendarHelper.ResolveInstanceTimeZone(null);

        Assert.Equal(systemZone.Id, zone.Id);
        Assert.Equal(systemZone.GetUtcOffset(timestamp), zone.GetUtcOffset(Instant.FromDateTimeOffset(timestamp)).ToTimeSpan());
    }

    [Theory]
    [InlineData("America/Toronto", 1)]
    [InlineData("US/Eastern", 1)]
    [InlineData("Asia/Tokyo", 2)]
    public void ResolveInstanceTimeZone_OnIanaId_UsesConfiguredLocalDate(string id, int expectedDay)
    {
        var instant = Instant.FromUtc(2025, 1, 2, 2, 0);

        var zone = InstanceCalendarHelper.ResolveInstanceTimeZone(id);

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
        var exception = Assert.Throws<InvalidOperationException>(() => InstanceCalendarHelper.ResolveInstanceTimeZone(id));
        Assert.Contains("TZ must be a valid IANA time zone identifier", exception.Message, StringComparison.Ordinal);
    }
}
