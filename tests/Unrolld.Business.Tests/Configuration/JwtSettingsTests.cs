using Microsoft.Extensions.Configuration;
using Unrolld.Business.Configuration;

namespace Unrolld.Business.Tests.Configuration;

public sealed class JwtSettingsTests
{
    [Fact]
    public void Bind_OnLargeUsableLifetimes_DoesNotApplyPolicyCaps()
    {
        var section = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = new string('k', 32),
            ["Jwt:AccessTokenExpirationMinutes"] = "2147483647",
            ["Jwt:RefreshTokenExpirationDays"] = "365000"
        }).Build().GetSection(JwtSettings.SectionName);
        var sut = new JwtSettings();

        sut.Bind(section);

        Assert.Equal(int.MaxValue, sut.AccessTokenExpirationMinutes);
        Assert.Equal(365000, sut.RefreshTokenExpirationDays);
        Assert.True(sut.HasUsableAccessTokenExpiry());
        Assert.True(sut.HasUsableRefreshTokenExpiry());
    }
}
