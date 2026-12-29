using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.Review;

public class CreateReviewRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long? GameId { get; set; }

    [Range(1, 5)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    public int Rating { get; set; }

    [Required, MaxLength(2000), NoNullByte]
    public string Text { get; set; } = default!;
}
