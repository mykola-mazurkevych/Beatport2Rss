using System.Net.Mime;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Beatport2Rss.Api.Transformers;

internal sealed class ValidationProblemOperationTransformer :
    IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (operation.Responses is null ||
            !operation.Responses.TryGetValue("400", out var response) ||
            response.Content is null ||
            !response.Content.TryGetValue(MediaTypeNames.Application.ProblemJson, out var content) ||
            content.Schema is null)
        {
            return Task.CompletedTask;
        }

        content.Schema = new OpenApiSchema
        {
            AllOf =
            [
                content.Schema,
                new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Properties = new Dictionary<string, IOpenApiSchema>
                    {
                        ["code"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "API version error code, when present." },
                        ["errors"] = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Object,
                            Description = "Field-specific validation errors, when present.",
                            AdditionalProperties = new OpenApiSchema
                            {
                                Type = JsonSchemaType.Array,
                                Items = new OpenApiSchema { Type = JsonSchemaType.String },
                            },
                        },
                    },
                },
            ],
        };

        return Task.CompletedTask;
    }
}
