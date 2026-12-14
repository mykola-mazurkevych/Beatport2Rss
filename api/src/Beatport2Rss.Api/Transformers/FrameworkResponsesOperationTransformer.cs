using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Beatport2Rss.Api.Transformers;

internal sealed class FrameworkResponsesOperationTransformer : IOpenApiOperationTransformer
{
    public Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (operation.Responses is null)
        {
            return Task.CompletedTask;
        }

        if (operation.Responses.TryGetValue("400", out var badRequest) && badRequest is OpenApiResponse badRequestResponse)
        {
            badRequestResponse.Description += " Invalid request binding may return an empty response body.";
        }

        if (operation.RequestBody is not null)
        {
            operation.Responses.TryAdd("415", new OpenApiResponse { Description = "Unsupported request content type; the response body may be empty." });
        }

        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any() || !metadata.OfType<IAuthorizeData>().Any())
        {
            return Task.CompletedTask;
        }

        foreach (var statusCode in new[] { "401", "403" })
        {
            if (operation.Responses.TryGetValue(statusCode, out var response) && response is OpenApiResponse authResponse)
            {
                authResponse.Description += " Authentication or authorization middleware may return an empty response body.";
            }
        }

        return Task.CompletedTask;
    }
}
