using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Unrolld.Business.Configuration;

public class JwtSettings
{
    public const string SectionName = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public int AccessTokenExpirationMinutes { get; set; } = 15;
    public int RefreshTokenExpirationDays { get; set; } = 7;

    internal void Bind(IConfigurationSection section)
    {
        Key = section[nameof(Key)] ?? Key;
        Issuer = section[nameof(Issuer)] ?? Issuer;
        Audience = section[nameof(Audience)] ?? Audience;
        AccessTokenExpirationMinutes = ReadLifetime(section, nameof(AccessTokenExpirationMinutes), AccessTokenExpirationMinutes);
        RefreshTokenExpirationDays = ReadLifetime(section, nameof(RefreshTokenExpirationDays), RefreshTokenExpirationDays);
    }

    internal bool HasUsableAccessTokenExpiry()
    {
        try
        {
            _ = DateTime.UtcNow.AddMinutes(AccessTokenExpirationMinutes);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    internal bool HasUsableRefreshTokenExpiry()
    {
        try
        {
            _ = DateTime.UtcNow.AddDays(RefreshTokenExpirationDays);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static int ReadLifetime(IConfigurationSection section, string input, int defaultValue)
    {
        try
        {
            return section.GetValue(input, defaultValue);
        }
        catch (InvalidOperationException)
        {
            throw InvalidSetting(input, "The lifetime must be a valid integer.");
        }
    }

    private static OptionsValidationException InvalidSetting(string input, string message) =>
        new(Options.DefaultName, typeof(JwtSettings), [$"{SectionName}:{input}: {message}"]);
}
