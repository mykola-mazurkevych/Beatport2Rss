using System.Net.Mime;
using Asp.Versioning.Builder;

using Beatport2Rss.Api.Endpoints.UserPlans.Actions;
using Beatport2Rss.Api.Endpoints.UserPlans.Responses;
using Beatport2Rss.Api.Transformers;
using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.UserPlans;

internal static class UserPlanEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildUserPlanEndpoints(ApiVersionSet versionSet)
        {
            var groupBuilder = routeBuilder
                .MapGroup("/user-plans")
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithTags("User plans");

            groupBuilder
                .MapGet(string.Empty, ListUserPlansEndpointAction.ExecuteAsync)
                .AllowAnonymous()
                .WithName(UserPlanEndpointNames.List)
                .WithSummary("List publicly available user plans")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.CursorPagination)
                .Produces<IEnumerable<UserPlanPaginableResponse>>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            return routeBuilder;
        }
    }
}
