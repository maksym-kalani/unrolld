using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Users;

public sealed class AddUserFavoriteGameRequest
{
    [Required]
    [Range(1, long.MaxValue)]
    public long? GameId { get; set; }
}
