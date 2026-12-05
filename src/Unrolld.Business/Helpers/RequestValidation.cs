using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;

namespace Unrolld.Business.Helpers;

internal static class RequestValidation
{
    public static void ValidateId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Contains('\0'))
            throw new BusinessValidationException(StringConstants.InvalidIdentifier);
    }

    public static void ValidateNormalizedIdentity(Func<string?> normalize, string field)
    {
        string? value;
        try
        {
            value = normalize();
        }
        catch (ArgumentException)
        {
            throw new BusinessValidationException(StringConstants.InvalidNormalizedIdentity.Format(field));
        }

        if (value?.Length > 256 || value?.Contains('\0') == true)
            throw new BusinessValidationException(StringConstants.InvalidNormalizedIdentity.Format(field));
    }

    public static void Validate(object? request)
    {
        if (request is null)
            throw new BusinessValidationException(StringConstants.RequestRequired);

        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), errors, true))
            throw new BusinessValidationException(string.Join(" ", errors.Select(e => e.ErrorMessage)));
    }
}
