using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Unrolld.Api.Attributes;

namespace Unrolld.Middleware;

public class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger,
    ILoggerFactory loggerFactory)
{
    private static readonly HashSet<string> SensitiveHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "Cookie", "Set-Cookie", "X-Api-Key", "X-Auth-Token"
    };

    private static readonly HashSet<string> SensitiveBodyFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "currentPassword", "newPassword", "token", "secret", "apiKey", "accessToken", "refreshToken"
    };

    private static readonly Regex SensitiveBodyFieldsPattern = new(
        @"(?<=""(?:password|token|secret|apiKey|accessToken|refreshToken)"":\s*)""[^""]*""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;

        var originalBodyStream = context.Response.Body;
        var endpoint = context.GetEndpoint();
        var skipBodies = endpoint?.Metadata.GetMetadata<SkipBodyLoggingAttribute>() is not null
            || request.ContentType?.TrimStart().StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) == true;
        using var responseBody = skipBodies ? null : new MemoryStream();
        if (responseBody is not null)
            context.Response.Body = responseBody;

        try
        {
            var stopwatch = Stopwatch.StartNew();
            var exceptionHandler = new ExceptionHandlingMiddleware(async ctx =>
            {
                if (logger.IsEnabled(LogLevel.Information))
                    logger.LogInformation("[{TraceId}] {Method} {Path}{QueryString}", traceId, request.Method, request.Path, request.QueryString);

                if (logger.IsEnabled(LogLevel.Debug))
                {
                    LogSanitizedHeaders(request.Headers, traceId);
                    if (!skipBodies && endpoint is null or RouteEndpoint)
                        await LogRequestBody(request, traceId);
                }

                await next(ctx);
            }, loggerFactory.CreateLogger<ExceptionHandlingMiddleware>());
            await exceptionHandler.InvokeAsync(context);
            stopwatch.Stop();

            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation("[{TraceId}] {Method} {Path} responded {StatusCode} in {ElapsedMs}ms",
                    traceId, request.Method, request.Path, context.Response.StatusCode, stopwatch.ElapsedMilliseconds);

            if (responseBody is not null)
            {
                if (logger.IsEnabled(LogLevel.Debug))
                    await LogResponseBody(responseBody, traceId);
                responseBody.Seek(0, SeekOrigin.Begin);
                await responseBody.CopyToAsync(originalBodyStream, CancellationToken.None);
            }
        }
        finally
        {
            context.Response.Body = originalBodyStream;
        }
    }

    private void LogSanitizedHeaders(IHeaderDictionary headers, string traceId)
    {
        var sanitized = new StringBuilder();
        foreach (var header in headers)
        {
            var value = SensitiveHeaders.Contains(header.Key) ? "***" : header.Value.ToString();
            sanitized.AppendLine(CultureInfo.CurrentCulture, $"  {header.Key}: {value}");
        }

        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("[{TraceId}] Request headers:\n{Headers}", traceId, sanitized);
    }

    private async Task LogRequestBody(HttpRequest request, string traceId)
    {
        if (request.ContentLength is null or 0)
            return;

        request.EnableBuffering();
        request.Body.Seek(0, SeekOrigin.Begin);
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        request.Body.Seek(0, SeekOrigin.Begin);

        var sanitizedBody = SanitizeBody(body, suppressRejectedJson: request.HasJsonContentType());
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug("[{TraceId}] Request body: {Body}", traceId, sanitizedBody);
    }

    private static string SanitizeBody(string body, bool suppressRejectedJson = false)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            using var output = new MemoryStream();
            using (var writer = new Utf8JsonWriter(output))
                WriteSanitizedJson(document.RootElement, writer);
            return Encoding.UTF8.GetString(output.ToArray());
        }
        catch (JsonException)
        {
            return suppressRejectedJson ? "[JSON body omitted]" : SensitiveBodyFieldsPattern.Replace(body, @"""***""");
        }
    }

    private static void WriteSanitizedJson(JsonElement element, Utf8JsonWriter writer)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    if (SensitiveBodyFields.Contains(property.Name))
                        writer.WriteStringValue("***");
                    else
                        WriteSanitizedJson(property.Value, writer);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                    WriteSanitizedJson(item, writer);
                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }

    private async Task LogResponseBody(MemoryStream responseBody, string traceId)
    {
        responseBody.Seek(0, SeekOrigin.Begin);
        var body = await new StreamReader(responseBody).ReadToEndAsync();
        responseBody.Seek(0, SeekOrigin.Begin);

        if (!string.IsNullOrEmpty(body))
        {
            var sanitizedBody = SanitizeBody(body);
            if (logger.IsEnabled(LogLevel.Debug))
                logger.LogDebug("[{TraceId}] Response body: {Body}", traceId, sanitizedBody);
        }
    }
}
