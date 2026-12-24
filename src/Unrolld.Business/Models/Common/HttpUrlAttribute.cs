using System.ComponentModel.DataAnnotations;
using Unrolld.Business.Constants;

namespace Unrolld.Business.Models.Common;

[AttributeUsage(AttributeTargets.Property)]
public class HttpUrlAttribute : ValidationAttribute
{
    public HttpUrlAttribute() : base(StringConstants.InvalidGameSystemLinkUrl) { }
    /// <inheritdoc />
    public override bool IsValid(object? value) => value is not string url
        || Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https"
        && !string.IsNullOrEmpty(uri.Host)
        && uri.IsWellFormedOriginalString();
}
