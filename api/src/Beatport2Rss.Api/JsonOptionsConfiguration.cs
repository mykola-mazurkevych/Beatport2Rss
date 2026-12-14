using System.Text.Json.Serialization;

using Microsoft.AspNetCore.Http.Json;

namespace Beatport2Rss.Api;

internal static class JsonOptionsConfiguration
{
    public static void Configure(JsonOptions options) =>
        options.SerializerOptions.Converters.Insert(0, new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
}
