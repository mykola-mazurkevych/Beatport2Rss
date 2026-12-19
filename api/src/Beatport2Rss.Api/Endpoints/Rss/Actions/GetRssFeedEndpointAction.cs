using System.Text;

using Beatport2Rss.Api.Application.UseCases.Feeds.Queries;
using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Common;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Rss.Actions;

internal static class GetRssFeedEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromRoute] Slug slug,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var ifModifiedSince = context.Request.GetTypedHeaders().IfModifiedSince;
        var query = new GetRssFeedQuery(slug, ifModifiedSince);
        var result = await mediator.Send(query, cancellationToken);

        return result.ToAspNetCoreResult(
            response => Results.Content(response.Content, MediaTypes.Rss, Encoding.UTF8),
            context);
    }
}
