using NodaTime;

namespace Unrolld.Business.Helpers;

internal static class InstanceCalendarHelper
{
    public static DateOnly GetDate(DateTimeOffset instant, DateTimeZone instanceZone) =>
        Instant.FromDateTimeOffset(instant).InZone(instanceZone).Date.ToDateOnly();
}
