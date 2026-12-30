using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Infrastructure.JsonConverters;

internal sealed class SubscriptionIdJsonConverter :
    JsonConverter<SubscriptionId>
{
    public override SubscriptionId Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options) =>
        SubscriptionId.Create(reader.GetGuid());

    public override void Write(
        Utf8JsonWriter writer,
        SubscriptionId value,
        JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
