using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Api.Endpoints.Subscriptions.Responses;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Common;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Actions;

internal static class GetSubscriptionEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] Slug slug,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new GetSubscriptionQuery(
            context.User.Id,
            slug);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(() => Results.Ok(SubscriptionResponse.Create(result.Value)), context);
    }
}
