using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Errors;

public static class ProblemDetailsHelper
{
    public static async Task WriteAsync(HttpContext context, int statusCode,
        string? title = null, Dictionary<string, object?>? extras = null)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";
        var problem = Create(context, statusCode, title);
        if (extras is not null)
        {
            foreach (var (key, value) in extras)
            {
                problem.Extensions[key] = value;
            }
        }

        await context.Response.WriteAsJsonAsync(problem, options: null,
            contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }

    public static ProblemDetails Create(HttpContext context, int statusCode, string? title = null)
    {
        if (statusCode == StatusCodes.Status401Unauthorized
            && string.IsNullOrWhiteSpace(context.Response.Headers.WWWAuthenticate))
            context.Response.Headers.WWWAuthenticate = "Bearer";

        return new()
        {
            Status = statusCode,
            Title = title ?? (statusCode == StatusCodes.Status500InternalServerError
                ? StringConstants.InternalError
                : ReasonPhrases.GetReasonPhrase(statusCode)),
            Type = RfcTypes.FromStatusCode(statusCode),
            Extensions = { ["traceId"] = GetTraceId(context) }
        };
    }

    private static string GetTraceId(HttpContext context)
        => Activity.Current?.Id ?? context.TraceIdentifier;
}
