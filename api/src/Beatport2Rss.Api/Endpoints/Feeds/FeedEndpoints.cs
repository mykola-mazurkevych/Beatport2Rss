using System.Net.Mime;

using Asp.Versioning.Builder;

using Beatport2Rss.Api.Endpoints.Feeds.Actions;
using Beatport2Rss.Api.Endpoints.Feeds.Requests;
using Beatport2Rss.Api.Endpoints.Feeds.Responses;
using Beatport2Rss.Api.Transformers;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Feeds;

internal static class FeedEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildFeedEndpoints(ApiVersionSet versionSet)
        {
            var groupBuilder = routeBuilder
                .MapGroup("feeds")
                .RequireAuthorization()
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithMetadata(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson))
                .WithTags("Feeds");

            groupBuilder
                .MapGet(string.Empty, ListFeedsEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.List)
                .WithDescription("List of feeds")
                .WithSummary("List")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.CursorPagination)
                .Produces<IEnumerable<FeedPaginableResponse>>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPost(string.Empty, CreateFeedEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.Create)
                .WithDescription("Create a new feed")
                .WithSummary("Create")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.CreatedLocation)
                .Accepts<CreateFeedRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status201Created)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapGet("/{slug}/subscriptions", ListFeedSubscriptionsEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.ListSubscriptions)
                .WithDescription("List subscriptions attached to a feed owned by the current user, oldest added first")
                .WithSummary("List Subscriptions")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.CursorPagination)
                .Produces<IEnumerable<FeedSubscriptionResponse>>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPost("/{slug}/subscriptions", CreateFeedSubscriptionEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.CreateSubscription)
                .WithDescription("Add a subscription to a feed")
                .WithSummary("Create Subscription")
                .Accepts<CreateFeedSubscriptionRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapGet("/{slug}", GetFeedEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.Get)
                .WithDescription("Get feed details by its slug")
                .WithSummary("Get Details")
                .Produces<FeedResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/{slug}", UpdateFeedEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.Update)
                .WithDescription("Update feed by its slug")
                .WithSummary("Update")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.RedirectLocation)
                .Accepts<UpdateFeedRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status302Found)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/{slug}/status", UpdateFeedStatusEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.UpdateStatus)
                .WithDescription("Update status of a feed by its slug")
                .WithSummary("Update Status")
                .Accepts<UpdateFeedStatusRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete("/{slug}/subscriptions/{subscriptionSlug}", DeleteFeedSubscriptionEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.DeleteSubscription)
                .WithDescription("Remove a subscription from a feed")
                .WithSummary("Delete Subscription")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete("/{slug}", DeleteFeedEndpointAction.ExecuteAsync)
                .WithName(FeedEndpointNames.Delete)
                .WithDescription("Delete a feed by its slug")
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
