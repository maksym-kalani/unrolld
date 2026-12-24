using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Tests.Models.Common;

public sealed class HttpUrlAttributeTests
{
    [Theory]
    [InlineData("HTTPS://Example.TEST/Rules%20Book?Mode=Full#Intro")]
    [InlineData("http://localhost:8080/rules")]
    public void IsValid_OnAbsoluteHttpUrl_PreservesSubmittedText(string url)
    {
        var sut = new HttpUrlAttribute();

        Assert.True(sut.IsValid(url));
    }

    [Theory]
    [InlineData("/relative")]
    [InlineData("ftp://example.test")]
    [InlineData("https://")]
    [InlineData("https://example.test/ space")]
    public void IsValid_OnInvalidHttpUrl_RejectsValue(string url)
    {
        var sut = new HttpUrlAttribute();

        Assert.False(sut.IsValid(url));
    }
}
