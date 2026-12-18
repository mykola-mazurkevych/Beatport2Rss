using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Sessions.Handlers;

internal static class RecordSessionActivityEndpointHandler
{
    public static async Task<IResult> Handle(
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new RecordSessionActivityCommand(context.User.SessionId), cancellationToken);
        return result.ToAspNetCoreResult(Results.NoContent, context);
    }
}
