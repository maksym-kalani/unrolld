using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Users;

public sealed class AddUserFavoriteGameSystemRequest
{
    [Required]
    public Guid? GameSystemId { get; set; }
}
