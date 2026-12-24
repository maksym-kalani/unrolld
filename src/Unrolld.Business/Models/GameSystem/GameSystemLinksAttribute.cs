using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;

namespace Unrolld.Business.Models.GameSystem;

[AttributeUsage(AttributeTargets.Property)]
public sealed class GameSystemLinksAttribute() : ValidationAttribute(StringConstants.InvalidGameSystemLinks)
{
    /// <inheritdoc />
    public override bool IsValid(object? value) => value is null
        || value is IReadOnlyList<GameSystemLinkRequest?> links
        && links.All(link => link is not null
            && Validator.TryValidateObject(link, new ValidationContext(link), [], true));
}
