using System.Text.Json;
using System.Text.Json.Serialization;

namespace Beatport2Rss.Common.Beatport.JsonConverters;

public sealed class UriJsonConverter :
    JsonConverter<Uri>
{
    public override Uri? Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException();
        }

        var value = reader.GetString();

        Uri? uri;
        return value switch
        {
            null => null,
            not null when Uri.TryCreate(value, UriKind.Absolute, out uri) => uri,
            not null when value.Contains("://", StringComparison.Ordinal) => null,
            not null when Uri.TryCreate($"https://{value}", UriKind.Absolute, out uri) => uri,
            _ => null,
        };
    }

    public override void Write(
        Utf8JsonWriter writer,
        Uri value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(value.OriginalString);
}
