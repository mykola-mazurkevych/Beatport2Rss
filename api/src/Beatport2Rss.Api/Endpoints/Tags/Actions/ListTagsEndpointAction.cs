using System.Text.Json;

using Beatport2Rss.Api.Application.UseCases.Tags.Queries;
using Beatport2Rss.Api.Endpoints.Tags.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Beatport2Rss.Api.Endpoints.Tags.Actions;

internal static class ListTagsEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [AsParameters] PaginationRequest pageNavigationRequest,
        [FromQuery] string? search,
        [FromServices] IMediator mediator,
        [FromServices] IOptionsSnapshot<JsonSerializerOptions> jsonSerializerOptionsSnapshot,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new ListTagsQuery(
            context.User.Id,
            pageNavigationRequest.ToPaginationQuery(),
            search);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                page.Info.ToHeaders(context);
                return Results.Ok(page.Dtos.Select(TagPaginableResponse.Create));
            },
            context);
    }
}
