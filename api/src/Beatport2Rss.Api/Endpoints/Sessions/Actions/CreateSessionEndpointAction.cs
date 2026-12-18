using System.ComponentModel.DataAnnotations;

using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Api.Endpoints.Sessions.Requests;
using Beatport2Rss.Api.Endpoints.Sessions.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Sessions.Actions;

internal static class CreateSessionEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromBody] [Required] CreateSessionRequest request,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var command = new CreateSessionCommand(
            request.EmailAddress,
            request.Password,
            context.Request.Headers.UserAgent,
            context.Connection.RemoteIpAddress?.ToString());
        var result = await mediator.Send(command, cancellationToken);
        return result.ToAspNetCoreResult(() => Results.CreatedAtRoute(SessionEndpointNames.GetCurrent, value: SessionResponse.Create(result.Value)), context);
    }
}
