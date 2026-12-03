using System.ComponentModel.DataAnnotations;

namespace Unrolld.Api.Tests.Helpers;

public class ProblemDetailsProbeRequest
{
    [Required]
    [StringLength(8)]
    public string Password { get; set; } = string.Empty;
}
