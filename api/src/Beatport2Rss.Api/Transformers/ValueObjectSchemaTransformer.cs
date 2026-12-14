using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Beatport2Rss.Api.Transformers;

internal sealed class ValueObjectSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;
        if (type == typeof(SessionId))
        {
            schema.Type = JsonSchemaType.String;
            schema.Format = "uuid";
        }
        else if (type == typeof(EmailAddress) || type == typeof(Slug))
        {
            schema.Type = JsonSchemaType.String;
        }
        else if (type == typeof(BeatportId))
        {
            schema.Type = JsonSchemaType.Integer;
            schema.Format = "int32";
        }

        return Task.CompletedTask;
    }
}
