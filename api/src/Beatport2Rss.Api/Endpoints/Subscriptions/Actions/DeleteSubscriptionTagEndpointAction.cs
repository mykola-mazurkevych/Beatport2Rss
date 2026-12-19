using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Common;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Actions;

internal static class DeleteSubscriptionTagEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] Slug slug,
        [FromRoute] Slug tagSlug,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var command = new DeleteSubscriptionTagCommand(
            context.User.Id,
            slug,
            tagSlug);
        var result = await mediator.Send(command, cancellationToken);
        return result.ToAspNetCoreResult(Results.NoContent, context);
    }
}
