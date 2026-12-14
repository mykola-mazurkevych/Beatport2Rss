using Beatport2Rss.Api.Endpoints.Rss;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Beatport2Rss.Api.Transformers;

internal sealed class RssHeadersOperationTransformer :
    IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (operation.OperationId != RssFeedEndpointNames.Get)
        {
            return Task.CompletedTask;
        }

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "If-Modified-Since",
            In = ParameterLocation.Header,
            Description = "Return 304 if the feed has not changed since this HTTP date.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        });

        foreach (var statusCode in new[] { "200", "304" })
        {
            if (operation.Responses is null ||
                !operation.Responses.TryGetValue(statusCode, out var response) ||
                response is not OpenApiResponse rssResponse)
            {
                throw new InvalidOperationException($"RSS response {statusCode} is missing from OpenAPI.");
            }

            rssResponse.Headers ??= new Dictionary<string, IOpenApiHeader>();
            rssResponse.Headers["Last-Modified"] = new OpenApiHeader
            {
                Description = "The HTTP date when the feed was last generated.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
            };
        }

        return Task.CompletedTask;
    }
}
