using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Users;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Users.Actions;

internal static class DeleteUserEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] UserId id,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var command = new DeleteUserCommand(id);
        var result = await mediator.Send(command, cancellationToken);
        return result.ToAspNetCoreResult(Results.NoContent, context);
    }
}
