using System.Collections.Frozen;

namespace Unrolld.Api.Helpers;

public static class RfcTypes
{
    private const string Base = "https://tools.ietf.org/html/rfc9110#section-";

    private static readonly FrozenDictionary<int, string> StatusCodeMap = new Dictionary<int, string>
    {
        [400] = $"{Base}15.5.1",
        [401] = $"{Base}15.5.2",
        [403] = $"{Base}15.5.4",
        [404] = $"{Base}15.5.5",
        [405] = $"{Base}15.5.6",
        [409] = $"{Base}15.5.10",
        [413] = $"{Base}15.5.14",
        [415] = $"{Base}15.5.16",
        [429] = "https://tools.ietf.org/html/rfc6585#section-4",
        [500] = $"{Base}15.6.1",
    }.ToFrozenDictionary();

    public static string FromStatusCode(int statusCode) =>
        StatusCodeMap.GetValueOrDefault(statusCode, "about:blank");
}
