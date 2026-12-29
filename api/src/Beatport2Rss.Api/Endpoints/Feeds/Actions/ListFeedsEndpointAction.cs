using Beatport2Rss.Api.Application.UseCases.Feeds.Queries;
using Beatport2Rss.Api.Endpoints.Feeds.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Feeds.Actions;

internal static class ListFeedsEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [AsParameters] CursorPaginationRequest paginationRequest,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new ListFeedsQuery(
            context.User.Id,
            paginationRequest.ToParameters());
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                page.Info.ToHeaders(context.Response.Headers);
                return Results.Ok(page.Dtos.Select(FeedPaginableResponse.Create));
            },
            context);
    }
}
