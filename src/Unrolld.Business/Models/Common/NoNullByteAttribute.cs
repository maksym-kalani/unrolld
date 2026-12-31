using System.ComponentModel.DataAnnotations;

namespace Unrolld.Business.Models.Common;

[AttributeUsage(AttributeTargets.All, AllowMultiple = false, Inherited = true)]
public class NoNullByteAttribute : ValidationAttribute
{
    public NoNullByteAttribute() : base("The {0} field must not contain a null character.") { }

    /// <inheritdoc />
    public override bool IsValid(object? value) =>
        value is not string s || !s.Contains('\0');
}
