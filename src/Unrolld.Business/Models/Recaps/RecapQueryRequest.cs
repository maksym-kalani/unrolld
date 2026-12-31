using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Recaps;

public sealed class RecapQueryRequest
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, PagedRequest.MaxPageSize)]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;

    [Range(1, 9999)]
    public int? Year { get; init; }
}
