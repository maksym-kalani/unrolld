using System.Text.Json;
using Unrolld.Business.Models.Recaps;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Mappers;

internal static class UserRecapMapper
{
    public static string ToSnapshotJson(this RecapMetricsResponse metrics) =>
        JsonSerializer.Serialize(metrics, JsonSerializerOptions.Web);

    public static UserRecapResponse ToResponse(this UserRecap recap) => new()
    {
        Id = recap.Id,
        Year = recap.Year,
        PeriodStartDate = recap.PeriodStartDate,
        PeriodEndDateExclusive = recap.PeriodEndDateExclusive,
        GeneratedAt = recap.GeneratedAt,
        Metrics = JsonSerializer.Deserialize<RecapMetricsResponse>(recap.Metrics, JsonSerializerOptions.Web)
            ?? throw new JsonException("The recap metrics snapshot is missing."),
    };
}
