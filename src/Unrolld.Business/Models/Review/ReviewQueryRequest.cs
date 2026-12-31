using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Review;

public class ReviewQueryRequest : PagedRequest
{
    public const string CreatedAt = nameof(ReviewResponse.CreatedAt);
    public const string Rating = nameof(ReviewResponse.Rating);

    [Range(1, long.MaxValue)]
    public long? AuthorId { get; set; }

    [Range(1, long.MaxValue)]
    public long? GameId { get; set; }
}
