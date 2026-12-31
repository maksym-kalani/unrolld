using System.Net;
using System.Text.Json;
using Xunit;

namespace Unrolld.IntegrationTests;

internal static class HttpAssert
{
    public static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        if (status == HttpStatusCode.Unauthorized)
            Assert.Contains(response.Headers.WwwAuthenticate, challenge => challenge.Scheme == "Bearer");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        Assert.Equal((int)status, root.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("title").GetString()));
        Assert.True(Uri.IsWellFormedUriString(root.GetProperty("type").GetString(), UriKind.Absolute));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("traceId").GetString()));
        Assert.False(root.TryGetProperty("stackTrace", out _));
        Assert.False(root.TryGetProperty("exception", out _));
        var instance = root.GetProperty("instance").GetString();
        Assert.StartsWith("/", instance, StringComparison.Ordinal);
        Assert.DoesNotContain("?", instance, StringComparison.Ordinal);
        if (root.TryGetProperty("detail", out var detail))
            Assert.False(string.IsNullOrWhiteSpace(detail.GetString()));
        if (root.TryGetProperty("errors", out var errors))
        {
            Assert.Equal(JsonValueKind.Object, errors.ValueKind);
            Assert.All(errors.EnumerateObject(), error =>
            {
                Assert.Equal(JsonValueKind.Array, error.Value.ValueKind);
                Assert.All(error.Value.EnumerateArray(), message => Assert.False(string.IsNullOrWhiteSpace(message.GetString())));
            });
        }
    }
}
