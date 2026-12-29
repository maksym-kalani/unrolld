using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Feed;

public sealed class FeedQueryRequest
{
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, PagedRequest.MaxPageSize)]
    public int PageSize { get; init; } = PagedRequest.DefaultPageSize;
}
