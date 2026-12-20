using System.ComponentModel;

using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Actions;

internal static class ListSubscriptionsEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromQuery] string search,
        [FromQuery] [Description("Optional filter: artist or label, case-insensitive.")] string? type,
        [FromQuery] string? next,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new ListSubscriptionsQuery(context.User.Id, search, type, next), cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                if (page.Next is not null)
                {
                    context.Response.Headers[ResponseHeaderNames.PageNext] = page.Next;
                }

                return Results.Ok(page.Items);
            },
            context);
    }
}
