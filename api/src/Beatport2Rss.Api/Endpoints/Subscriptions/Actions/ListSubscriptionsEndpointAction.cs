using System.ComponentModel;

using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Api.Endpoints.Subscriptions.Requests;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Actions;

internal static class ListSubscriptionsEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [AsParameters] PaginationRequest paginationRequest,
        [FromQuery] string search,
        [FromQuery] [Description("Optional filter: artist or label, case-insensitive.")] SubscriptionTypeFilter? type,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new ListSubscriptionsQuery(context.User.Id, paginationRequest.ToPaginationQuery(), search, type?.Value);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                page.Info.ToHeaders(context);
                return Results.Ok(page.Dtos);
            },
            context);
    }
}
