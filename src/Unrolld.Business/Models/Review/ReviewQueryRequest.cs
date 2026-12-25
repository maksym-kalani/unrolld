using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Review;

public class ReviewQueryRequest : PagedRequest
{
    public const string CreatedAt = nameof(ReviewResponse.CreatedAt);
    public const string Rating = nameof(ReviewResponse.Rating);

    [NoNullByte]
    public string? AuthorId { get; set; }

    public Guid? GameSystemId { get; set; }
}
