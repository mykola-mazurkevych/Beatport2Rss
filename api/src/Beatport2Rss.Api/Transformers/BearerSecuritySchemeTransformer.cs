using Beatport2Rss.Api.Endpoints.EmailConfirmations;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Beatport2Rss.Api.Transformers;

internal sealed class BearerSecuritySchemeTransformer(
    IAuthenticationSchemeProvider authenticationSchemeProvider) :
    IOpenApiDocumentTransformer
{
    private static readonly HashSet<(string Path, HttpMethod Method)> OperationsToExcludeSecurityRequirements =
    [
        (EmailConfirmationEndpoints.ResourceRoute, HttpMethod.Get),
        (EmailConfirmationEndpoints.ResourceRoute, HttpMethod.Put),
    ];

    public async Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var authenticationSchemes = await authenticationSchemeProvider.GetAllSchemesAsync();
        if (authenticationSchemes.All(a => a.Name != "Bearer"))
        {
            return;
        }

        var bearerScheme = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "JWT Authorization header using the Bearer scheme."
        };

        document.Components ??= new OpenApiComponents();

        document.AddComponent("Bearer", bearerScheme);

        var securityRequirement = new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] };

        var operations = document.Paths
            .Where(path => path.Value.Operations is not null)
            .SelectMany(path => (path.Value.Operations ?? [])
                .Where(operation => !OperationsToExcludeSecurityRequirements.Contains((path.Key, operation.Key)))
                .Select(operation => operation.Value));
        foreach (var operation in operations)
        {
            operation.Security ??= [];
            operation.Security.Add(securityRequirement);
        }
    }
}