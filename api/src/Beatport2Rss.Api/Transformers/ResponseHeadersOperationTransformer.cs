using Beatport2Rss.Api.Constants;

using Microsoft.AspNetCore.OpenApi;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;

namespace Beatport2Rss.Api.Transformers;

internal static class ResponseHeadersOperationTransformer
{
    public static Task Pagination(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var headers = GetHeaders(operation, "200");
        headers[ResponseHeaderNames.PageSize] = Header("Page size.", JsonSchemaType.Integer);
        headers[ResponseHeaderNames.PageTotalCount] = Header("Total number of pages.", JsonSchemaType.Integer);
        headers[ResponseHeaderNames.PageItemsCount] = Header("Number of items in this page.", JsonSchemaType.Integer);
        headers[ResponseHeaderNames.PageTotalItemsCount] = Header("Total number of items.", JsonSchemaType.Integer);
        AddNextPageHeader(headers);
        headers[ResponseHeaderNames.PagePrevious] = Header("Cursor for the previous page, when available.", JsonSchemaType.String);
        return Task.CompletedTask;
    }

    public static Task NextPage(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        AddNextPageHeader(GetHeaders(operation, "200"));
        return Task.CompletedTask;
    }

    public static Task CreatedLocation(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken) =>
        AddLocation(operation, "201");

    public static Task RedirectLocation(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken) =>
        AddLocation(operation, "302");

    private static void AddNextPageHeader(IDictionary<string, IOpenApiHeader> headers) =>
        headers[ResponseHeaderNames.PageNext] = Header("Cursor for the next page, when available.", JsonSchemaType.String);

    private static Task AddLocation(OpenApiOperation operation, string statusCode)
    {
        GetHeaders(operation, statusCode)[HeaderNames.Location] = Header("URI of the resource.", JsonSchemaType.String);
        return Task.CompletedTask;
    }

    private static IDictionary<string, IOpenApiHeader> GetHeaders(OpenApiOperation operation, string statusCode) =>
        operation.Responses is null ||
        !operation.Responses.TryGetValue(statusCode, out var response) ||
        response is not OpenApiResponse openApiResponse
            ? throw new InvalidOperationException($"Response {statusCode} is missing from OpenAPI operation {operation.OperationId}.")
            : openApiResponse.Headers ??= new Dictionary<string, IOpenApiHeader>();

    private static OpenApiHeader Header(string description, JsonSchemaType type) =>
        new() { Description = description, Schema = new OpenApiSchema { Type = type } };
}
