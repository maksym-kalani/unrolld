using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Users;

public sealed class AddUserFavoriteGameRequest
{
    [Required]
    public Guid? GameId { get; set; }
}
