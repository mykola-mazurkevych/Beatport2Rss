using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Endpoints.EmailConfirmations.Requests;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.EmailConfirmations.Actions;

internal static class ConfirmEmailEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] EmailConfirmationId id,
        [FromBody] ConfirmEmailRequest request,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var command = new ConfirmEmailConfirmationCommand(id, request.IsConfirmed);
        var result = await mediator.Send(command, cancellationToken);
        return result.ToAspNetCoreResult(Results.NoContent, context);
    }
}
