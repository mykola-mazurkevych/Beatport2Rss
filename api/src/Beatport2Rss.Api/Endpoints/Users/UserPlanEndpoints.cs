using System.Net.Mime;
using Asp.Versioning.Builder;
using Beatport2Rss.Api.Application.UseCases.Users.Queries;
using Beatport2Rss.Api.Extensions;
using Mediator;
using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Users;

internal static class UserPlanEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildAdminUserPlanEndpoints(ApiVersionSet versionSet)
        {
            routeBuilder.MapGroup("/admin/user-plans")
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithTags("Users")
                .RequireAuthorization("Administrator")
                .MapGet("", ListAsync)
                .WithName("AdminUserPlanList")
                .Produces<IEnumerable<UserPlanResponse>>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);
            return routeBuilder;
        }
    }

    private static async Task<IResult> ListAsync(IMediator mediator, HttpContext context, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new ListUserPlansQuery(), cancellationToken);
        return result.ToAspNetCoreResult(plans => Results.Ok(plans.Select(plan =>
            new UserPlanResponse(plan.Id.Value, plan.Name, plan.MaxFeedsPerUser, plan.MaxSubscriptionsPerFeed, plan.IsHidden))), context);
    }

    private sealed record UserPlanResponse(Guid Id, string Name, int? MaxFeedsPerUser, int? MaxSubscriptionsPerFeed, bool IsHidden);
}
