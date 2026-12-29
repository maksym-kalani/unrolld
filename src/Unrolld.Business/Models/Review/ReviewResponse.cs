namespace Unrolld.Business.Models.Review;

public class ReviewResponse
{
    public long Id { get; set; }
    public int Rating { get; set; }
    public string Text { get; set; } = default!;
    public long AuthorId { get; set; }
    public DateTime CreatedAt { get; set; }
}
