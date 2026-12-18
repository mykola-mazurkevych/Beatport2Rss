using Beatport2Rss.Api.Application.UseCases.Users.Queries;
using Beatport2Rss.Api.Endpoints.Users.Responses;
using Beatport2Rss.Api.Extensions;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Users.Actions;

internal static class GetCurrentUserEndpointAction
{
    public static async Task<IResult> ExecuteAsync(
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var query = new GetUserQuery(context.User.Id);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(() => Results.Ok(UserResponse.Create(result.Value)), context);
    }
}
