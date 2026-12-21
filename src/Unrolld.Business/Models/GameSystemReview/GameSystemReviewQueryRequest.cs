using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystemReview;

public class GameSystemReviewQueryRequest : PagedRequest
{
    public const string CreatedAt = nameof(GameSystemReviewResponse.CreatedAt);
    public const string Rating = nameof(GameSystemReviewResponse.Rating);
}
