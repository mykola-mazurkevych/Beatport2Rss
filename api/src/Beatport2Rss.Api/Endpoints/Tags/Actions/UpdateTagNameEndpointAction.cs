using System.ComponentModel.DataAnnotations;

using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Api.Endpoints.Tags.Requests;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Common;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Tags.Actions;

internal static class UpdateTagNameEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] Slug slug,
        [FromBody] [Required] UpdateTagNameRequest request,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var command = new UpdateTagNameCommand(
            context.User.Id,
            slug,
            request.Name);
        var result = await mediator.Send(command, cancellationToken);
        return result.ToAspNetCoreResult(() => Results.RedirectToRoute(TagEndpointNames.Get, routeValues: new { slug = result.Value }), context);
    }
}
