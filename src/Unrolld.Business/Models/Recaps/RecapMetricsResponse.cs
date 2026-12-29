namespace Unrolld.Business.Models.Recaps;

public sealed class RecapMetricsResponse
{
    public required RecapPlayActivityResponse PlayActivity { get; init; }
    public required RecapSessionRolesResponse SessionRoles { get; init; }
    public required RecapSharedPlayResponse SharedPlay { get; init; }
    public required RecapCalendarActivityResponse CalendarActivity { get; init; }
    public required RecapCatalogInterestsResponse CatalogInterests { get; init; }
    public required RecapReviewsResponse Reviews { get; init; }
}
