using Asp.Versioning.OpenApi;

using Beatport2Rss.Api.Transformers;

namespace Beatport2Rss.Api;

internal static class OpenApiConfiguration
{
    public static void Configure(VersionedOpenApiOptions options)
    {
        options.Document.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
        options.Document.AddOperationTransformer<BearerSecurityOperationTransformer>();
        options.Document.AddOperationTransformer<FrameworkResponsesOperationTransformer>();
        options.Document.AddOperationTransformer<RssHeadersOperationTransformer>();
        options.Document.AddOperationTransformer<ValidationProblemOperationTransformer>();
        options.Document.AddSchemaTransformer<ValueObjectSchemaTransformer>();
    }
}
