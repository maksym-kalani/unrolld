namespace Unrolld.Business.Models.GameSystemReview;

public class GameSystemReviewResponse
{
    public Guid Id { get; set; }
    public int Rating { get; set; }
    public string Text { get; set; } = default!;
    public string AuthorId { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
}
