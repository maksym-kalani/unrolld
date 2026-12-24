using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Models.GameSystem;

public sealed class GameSystemLinkRequest : IValidatableObject
{
    [Required]
    [MaxLength(200)]
    [NoNullByte]
    public string Name { get; set; } = default!;

    [Required]
    [MaxLength(2000)]
    [NoNullByte]
    public string Url { get; set; } = default!;

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || string.IsNullOrEmpty(uri.Host)
            || !uri.IsWellFormedOriginalString())
            yield return new ValidationResult(StringConstants.InvalidGameSystemLinkUrl, [nameof(Url)]);
    }
}
