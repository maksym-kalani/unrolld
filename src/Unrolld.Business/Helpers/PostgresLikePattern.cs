using System.Globalization;

namespace Unrolld.Business.Helpers;

internal static class PostgresLikePattern
{
    public const string EscapeCharacter = "\\";

    public static string? ForLiteralSubstring(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return "%" + value.ToLower(CultureInfo.CurrentCulture)
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter, StringComparison.Ordinal)
            .Replace("%", EscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", EscapeCharacter + "_", StringComparison.Ordinal) + "%";
    }
}
