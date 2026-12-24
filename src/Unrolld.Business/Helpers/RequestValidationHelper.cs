using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Models.Users;

namespace Unrolld.Business.Helpers;

internal static class RequestValidationHelper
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


        if (request is CreateGameSystemRequest createRequest)
            Validate(createRequest.Links);
        else if (request is UpdateGameSystemRequest updateRequest)
            Validate(updateRequest.Links);
        else if (request is GameSystemQueryRequest { Tags: { } tags })
            foreach (var value in tags)
                Validate(new GameSystemTagRequest { Value = value });
        else if (request is ReplaceUserProfileLinksRequest replaceRequest)
            foreach (var link in replaceRequest.Links ?? [])
                Validate((object?)link);
    }

    public static void Validate(IReadOnlyList<GameSystemLinkRequest?>? links)
    {
        if (links is null)
            return;

        foreach (var link in links)
            Validate((object?)link);
    }
}
