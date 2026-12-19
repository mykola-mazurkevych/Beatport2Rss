using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Common.Domain.Tags;

namespace Beatport2Rss.Api.Infrastructure.JsonConverters;

internal sealed class TagIdJsonConverter : JsonConverter<TagId>
{
    public override TagId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            // Older cursors used the default object representation of TagId.
            using var document = JsonDocument.ParseValue(ref reader);
            var property = options.PropertyNamingPolicy?.ConvertName(nameof(TagId.Value)) ?? nameof(TagId.Value);
            if (document.RootElement.TryGetProperty(property, out var value) && value.TryGetGuid(out var id))
            {
                return TagId.Create(id);
            }

            throw new JsonException("The tag cursor contains an invalid tag ID.");
        }

        return TagId.Create(reader.GetGuid());
    }

    public override void Write(Utf8JsonWriter writer, TagId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
