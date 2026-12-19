using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Common.Domain.Tags;

namespace Beatport2Rss.Api.Infrastructure.JsonConverters;

internal sealed class TagIdJsonConverter :
    JsonConverter<TagId>
{
    public override TagId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        TagId.Create(reader.GetGuid());

    public override void Write(Utf8JsonWriter writer, TagId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
