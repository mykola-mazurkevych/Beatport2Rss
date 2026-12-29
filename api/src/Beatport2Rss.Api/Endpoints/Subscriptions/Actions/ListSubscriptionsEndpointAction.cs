using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Api.Endpoints.Subscriptions.Requests;
using Beatport2Rss.Api.Endpoints.Subscriptions.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Actions;

internal static class ListSubscriptionsEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [AsParameters] OffsetPaginationRequest paginationRequest,
        [AsParameters] SubscriptionsFilterRequest filterRequest,
        [FromQuery] string? search,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new ListSubscriptionsQuery(
            context.User.Id,
            paginationRequest.ToParameters(),
            filterRequest.Type,
            search);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                page.Info.ToHeaders(context.Response.Headers);
                return Results.Ok(page.Dtos.Select(SubscriptionPaginableResponse.Create));
            },
            context);
    }
}
