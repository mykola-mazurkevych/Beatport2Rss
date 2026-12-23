using Beatport2Rss.Api.Application.UseCases.UserPlans.Queries;
using Beatport2Rss.Api.Endpoints.UserPlans.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.UserPlans.Actions;

internal static class ListUserPlansEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [AsParameters] PaginationRequest pageNavigationRequest,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new ListUserPlansQuery(pageNavigationRequest.ToPaginationQuery());
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                page.Info.ToHeaders(context);
                return Results.Ok(page.Dtos.Select(UserPlanPaginableResponse.Create));
            },
            context);
    }
}
