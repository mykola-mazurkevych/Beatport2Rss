using System.Net.Mime;

using Asp.Versioning.Builder;

using Beatport2Rss.Api.Endpoints.Subscriptions.Actions;
using Beatport2Rss.Api.Endpoints.Subscriptions.Requests;
using Beatport2Rss.Api.Endpoints.Subscriptions.Responses;
using Beatport2Rss.Api.Transformers;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Subscriptions;

internal static class SubscriptionEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildSubscriptionEndpoints(ApiVersionSet versionSet)
        {
            var groupBuilder = routeBuilder
                .MapGroup("subscriptions")
                .RequireAuthorization()
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithMetadata(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson))
                .WithTags("Subscriptions");

            groupBuilder
                .MapGet(string.Empty, ListSubscriptionsEndpointAction.ExecuteAsync)
                .WithName(SubscriptionEndpointNames.List)
                .WithDescription(
                    "Find Beatport artists or labels by name. Set the required type parameter to Artist or Label. " +
                    "The pageNumber parameter defaults to 1 and values below 1 use the first page. " +
                    "Page size defaults to 20 and is limited to 1 through 100. " +
                    "If Beatport returns an empty page, including a page beyond the available results, " +
                    "the API returns 200 OK with an empty array and the effective page number in X-Page-Number.")
                .WithSummary("List Beatport subscription candidates")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.OffsetPagination)
                .Produces<IEnumerable<SubscriptionPaginableResponse>>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status502BadGateway, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPost(string.Empty, RequestSubscriptionEndpointAction.ExecuteAsync)
                .WithName(SubscriptionEndpointNames.Create)
                .WithDescription("Request creating a subscription by type. The type value is case-insensitive.")
                .WithSummary("Request Subscription Creation")
                .Accepts<RequestSubscriptionRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status202Accepted)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapGet("{slug}", GetSubscriptionEndpointAction.ExecuteAsync)
                .WithName(SubscriptionEndpointNames.Get)
                .WithDescription("Get a subscription by slug")
                .WithSummary("Get Subscription")
                .Produces<SubscriptionResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPost("{slug}/tags", CreateSubscriptionTagEndpointAction.ExecuteAsync)
                .WithName(SubscriptionEndpointNames.CreateTag)
                .WithDescription("Add tag to a subscription")
                .WithSummary("Create Subscription Tag")
                .Accepts<CreateSubscriptionTagRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete("{slug}/tags", DeleteSubscriptionTagsEndpointAction.ExecuteAsync)
                .WithName(SubscriptionEndpointNames.DeleteTags)
                .WithDescription("Delete all tags from a subscription")
                .WithSummary("Delete Subscription Tags")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete("{slug}/tags/{tagSlug}", DeleteSubscriptionTagEndpointAction.ExecuteAsync)
                .WithName(SubscriptionEndpointNames.DeleteTag)
                .WithDescription("Delete tag from a subscription")
                .WithSummary("Delete Subscription Tag")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            return routeBuilder;
        }
    }
}
