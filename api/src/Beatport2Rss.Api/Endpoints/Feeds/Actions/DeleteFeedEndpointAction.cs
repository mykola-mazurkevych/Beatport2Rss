using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Common;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Feeds.Actions;

internal static class DeleteFeedEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] Slug slug,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var command = new DeleteFeedCommand(
            context.User.Id,
            slug);
        var result = await mediator.Send(command, cancellationToken);
        return result.ToAspNetCoreResult(Results.NoContent, context);
    }
}
