using System.ComponentModel.DataAnnotations;

using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Api.Endpoints.Tags.Requests;
using Beatport2Rss.Api.Endpoints.Tags.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Tags.Actions;

internal static class CreateTagEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromBody] [Required] CreateTagRequest request,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var command = new CreateTagCommand(
            context.User.Id,
            request.Name);
        var result = await mediator.Send(command, cancellationToken);
        return result.ToAspNetCoreResult(() => Results.CreatedAtRoute(TagEndpointNames.Get, new { slug = result.Value.Slug }, TagResponse.Create(result.Value)), context);
    }
}
