using Unrolld.Business.Constants;

namespace Unrolld.Business.Exceptions;

public class PasswordValidationException(IEnumerable<string> errors)
    : Exception(StringConstants.PasswordValidationFailed)
{
    public IReadOnlyList<string> Errors { get; } = errors.ToList().AsReadOnly();
}
