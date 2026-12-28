using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Unrolld.Business.Constants;

namespace Unrolld.Api.Helpers;

public static class ProblemDetailsHelper
{
    public static async Task WriteAsync(HttpContext context, int statusCode,
        string? detail = null, IDictionary<string, string[]>? errors = null)
    {
        context.Response.StatusCode = statusCode;
        var problem = Create(context, statusCode, detail, errors);
        await context.Response.WriteAsJsonAsync((object)problem, options: null,
            contentType: "application/problem+json", cancellationToken: context.RequestAborted);
    }

    public static ProblemDetails Create(HttpContext context, int statusCode,
        string? detail = null, IDictionary<string, string[]>? errors = null)
    {
        if (statusCode == StatusCodes.Status401Unauthorized
            && string.IsNullOrWhiteSpace(context.Response.Headers.WWWAuthenticate))
            context.Response.Headers.WWWAuthenticate = "Bearer";

        ProblemDetails problem = errors is null ? new ProblemDetails() : new ValidationProblemDetails(errors);
        var path = context.Request.PathBase.Add(context.Request.Path).Value;
        problem.Status = statusCode;
        problem.Title = ReasonPhrases.GetReasonPhrase(statusCode);
        problem.Detail = statusCode >= StatusCodes.Status500InternalServerError ? StringConstants.InternalError : detail;
        problem.Type = RfcTypes.FromStatusCode(statusCode);
        problem.Instance = string.IsNullOrEmpty(path) ? "/" : path;
        problem.Extensions["traceId"] = GetTraceId(context);
        return problem;
    }

    private static string GetTraceId(HttpContext context)
        => Activity.Current?.Id ?? context.TraceIdentifier;
}
