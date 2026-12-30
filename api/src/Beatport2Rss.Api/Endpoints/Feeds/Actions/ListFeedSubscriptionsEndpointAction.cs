using Beatport2Rss.Api.Application.UseCases.Feeds.Queries;
using Beatport2Rss.Api.Endpoints.Feeds.Responses;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Common;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Feeds.Actions;

internal static class ListFeedSubscriptionsEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] Slug slug,
        [AsParameters] CursorPaginationRequest paginationRequest,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new ListFeedSubscriptionsQuery(
            context.User.Id,
            slug,
            paginationRequest.ToParameters());
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                page.Info.ToHeaders(context.Response.Headers);
                return Results.Ok(page.Dtos.Select(FeedSubscriptionResponse.Create));
            },
            context);
    }
}
