using Beatport2Rss.Api.Application.UseCases.Users.Queries;
using Beatport2Rss.Api.Endpoints.Users.Responses;
using Beatport2Rss.Api.Extensions;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Users.Handlers;

internal static class ListUsersEndpointHandler
{
    public static async Task<IResult> Handle(
        [FromQuery] string? email,
        [AsParameters] PaginationRequest pagination,
        [FromServices] IMediator mediator,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new ListUsersQuery(email, pagination.ToPagination()), cancellationToken);
        return result.ToAspNetCoreResult(page =>
        {
            page.Info.ToHeaders(context);
            return Results.Ok(page.Dtos.Select(AdminUserResponse.Create));
        }, context);
    }
}
