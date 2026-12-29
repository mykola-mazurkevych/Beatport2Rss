using Beatport2Rss.Api.Application.UseCases.Tags.Queries;
using Beatport2Rss.Api.Endpoints.Tags.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Tags.Actions;

internal static class ListTagsEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [AsParameters] CursorPaginationRequest pageRequest,
        [FromQuery] string? search,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new ListTagsQuery(
            context.User.Id,
            pageRequest.ToParameters(),
            search);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                page.Info.ToHeaders(context.Response.Headers);
                return Results.Ok(page.Dtos.Select(TagPaginableResponse.Create));
            },
            context);
    }
}
