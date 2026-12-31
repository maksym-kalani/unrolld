using NodaTime;
using NodaTime.TimeZones;

namespace Unrolld.Business.Helpers;

internal static class InstanceCalendarHelper
{
    public static DateTimeZone ResolveInstanceTimeZone(string? timeZoneId)
    {
        if (timeZoneId is null)
            return BclDateTimeZone.ForSystemDefault();

        var provider = DateTimeZoneProviders.Tzdb;
        if (!provider.Ids.Contains(timeZoneId, StringComparer.Ordinal))
            throw new InvalidOperationException("TZ must be a valid IANA time zone identifier, such as Europe/Kyiv.");

        return provider[timeZoneId];
    }

    public static DateOnly GetDate(DateTimeOffset instant, DateTimeZone instanceZone) =>
        Instant.FromDateTimeOffset(instant).InZone(instanceZone).Date.ToDateOnly();
}
