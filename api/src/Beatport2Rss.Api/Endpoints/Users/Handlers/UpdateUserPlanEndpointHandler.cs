using System.ComponentModel.DataAnnotations;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Endpoints.Users.Requests;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Users;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Users.Handlers;

internal static class UpdateUserPlanEndpointHandler
{
    public static async Task<IResult> Handle(
        [FromRoute] UserId id,
        [FromBody, Required] UpdateUserPlanRequest request,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new UpdateUserPlanCommand(id, request.UserPlanId), cancellationToken);
        return result.ToAspNetCoreResult(Results.NoContent, context);
    }
}
