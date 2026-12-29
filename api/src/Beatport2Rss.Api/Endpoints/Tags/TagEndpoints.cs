using System.Net.Mime;

using Asp.Versioning.Builder;

using Beatport2Rss.Api.Endpoints.Tags.Actions;
using Beatport2Rss.Api.Endpoints.Tags.Requests;
using Beatport2Rss.Api.Endpoints.Tags.Responses;
using Beatport2Rss.Api.Transformers;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Tags;

internal static class TagEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildTagEndpoints(ApiVersionSet versionSet)
        {
            var groupBuilder = routeBuilder
                .MapGroup("tags")
                .RequireAuthorization()
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithMetadata(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson))
                .WithTags("Tags");

            groupBuilder
                .MapGet(string.Empty, ListTagsEndpointAction.ExecuteAsync)
                .WithName(TagEndpointNames.List)
                .WithDescription("List tags")
                .WithSummary("List")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.CursorPagination)
                .Produces<IEnumerable<TagPaginableResponse>>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPost(string.Empty, CreateTagEndpointAction.ExecuteAsync)
                .WithName(TagEndpointNames.Create)
                .WithDescription("Create a new tag")
                .WithSummary("Create")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.CreatedLocation)
                .Accepts<CreateTagRequest>(MediaTypeNames.Application.Json)
                .Produces<TagResponse>(StatusCodes.Status201Created, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapGet("/{slug}", GetTagEndpointAction.ExecuteAsync)
                .WithName(TagEndpointNames.Get)
                .WithDescription("Get tag details by its slug")
                .WithSummary("Get Details")
                .Produces<TagResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/{slug}/name", UpdateTagNameEndpointAction.ExecuteAsync)
                .WithName(TagEndpointNames.UpdateName)
                .WithDescription("Update tag's name by its slug")
                .WithSummary("Update Name")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.RedirectLocation)
                .Accepts<UpdateTagNameRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status302Found)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete("/{slug}", DeleteTagEndpointAction.ExecuteAsync)
                .WithName(TagEndpointNames.Delete)
                .WithDescription("Delete a tag by its slug")
                .WithSummary("Delete")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            return routeBuilder;
        }
    }
}
