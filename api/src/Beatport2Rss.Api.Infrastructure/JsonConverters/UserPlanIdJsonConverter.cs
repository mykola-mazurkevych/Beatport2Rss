using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Api.Domain.UserPlans;

namespace Beatport2Rss.Api.Infrastructure.JsonConverters;

internal sealed class UserPlanIdJsonConverter : JsonConverter<UserPlanId>
{
    public override UserPlanId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        UserPlanId.Create(reader.GetGuid());

    public override void Write(Utf8JsonWriter writer, UserPlanId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
